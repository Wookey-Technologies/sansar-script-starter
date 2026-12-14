/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>M4b broadcast interactive HUD demo built from ONE broadcast layer using public Sansar.Simulation
/// HUD APIs and ScriptLibrary.Hud kits only.</summary>
/// <remarks>Combines:
/// (a) Concept 01 top-center countdown, CORAL/TEAL team scores, three-way vote row with script-owned aggregate
///     badge totals, and bottom-right Leave Round / Ready buttons + ready progress bar;
/// (b) Concept 09 segmented Single Stack (Play / Build / Photo) on the same broadcast layer whose selection stays
///     player-local until a canonical script reset (/reset);
/// (c) Broadcast settings Slider ("Volume", 0..100 step 5) logging per-session Change and Commit events without
///     mutating the shared canonical value unless /slider-set is run;
/// (d) Optional hidden-by-default broadcast Grid + Scroll strip (/extras on|off) for verifying broadcast
///     cell-selector clicks and broadcast Scroll automation.</remarks>
public class HudPartyBroadcastDemo : SceneObjectScript
{
    private static readonly string[] VoteNames = new[] { "Tag", "Hide & Seek", "Freeze Dance" };
    private static readonly string[] ModeNames = new[] { "Play", "Build", "Photo" };
    private static readonly string[] ModeIcons = new[] { "play", "box", "photo" };

    private HudLayer broadcastLayer;
    private HudText readySummaryText;
    private HudProgress readyProgress;

    private ButtonRow voteRow;
    private readonly HudButton[] voteButtons = new HudButton[3];
    private ButtonRow readyRow;
    private HudButton leaveButton;
    private HudButton readyButton;

    private HudPanel modePanel;
    private HudStack modeStack;
    private readonly HudButton[] modeButtons = new HudButton[3];

    private HudPanel settingsPanel;
    private HudSlider volumeSlider;
    private HudText volumeCanonicalText;

    // Optional automation-check strip (hidden by default so Concept 01/09 visuals stay uncluttered).
    private HudGrid extrasGrid;
    private HudScroll extrasScroll;

    private readonly HashSet<SessionId> activeSessions = new HashSet<SessionId>();
    private readonly HashSet<SessionId> readySessions = new HashSet<SessionId>();
    private readonly Dictionary<SessionId, int> sessionVotes = new Dictionary<SessionId, int>();
    private readonly int[] voteCounts = new int[3];
    private bool deferVoteTotals;

    private int voteEventCounter;
    private int readyEventCounter;
    private int modeEventCounter;
    private int sliderEventCounter;
    private int extrasClickCounter;

    /// <summary>Builds the single shared broadcast layer and subscribes to per-session events and chat commands.</summary>
    public override void Init()
    {
        ScenePrivate.Hud.SetTheme(HudTheme.Native);
        broadcastLayer = ScenePrivate.Hud.CreateLayer("party-broadcast");

        BuildScoreboard();
        BuildModeSingleStack();
        BuildSettingsSlider();
        BuildVoteRow();
        BuildReadyControls();
        BuildExtrasStrip();

        broadcastLayer.SubscribeToDismissed(OnDismissed);
        ScenePrivate.User.Subscribe(User.AddUser, OnUserAdded);
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);

        foreach (AgentPrivate agent in ScenePrivate.GetAgents())
        {
            if (agent != null && agent.AgentInfo != null)
            {
                activeSessions.Add(agent.AgentInfo.SessionId);
            }
        }
        RefreshReadySummary();

        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "Initialized single broadcast layer party-broadcast activeSessions=" + activeSessions.Count);
    }

    private void BuildScoreboard()
    {
        // Concept 01 top-center round header, countdown, and progress bar (OffsetY >= 62 clears the 56 px top mode chip).
        CreateText("ROUND 3 OF 5",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 0, 62, 280, 20, 14, HudWeight.Bold, HudAlignment.Center,
            new Color(0.92f, 0.95f, 0.97f, 0.92f)).Visible = true;

        HudText timer = CreateText("",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 0, 80, 240, 48, 42, HudWeight.Bold, HudAlignment.Center,
            Color.White);
        timer.Countdown(300, HudTimeFormat.MinutesSeconds, "", "");
        timer.Visible = true;

        HudProgress roundBar = broadcastLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 134,
            Width = 260,
            Height = 6,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        roundBar.FillColor = new Color(0.106f, 0.741f, 0.816f, 1.0f);
        roundBar.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        roundBar.Value = 0.62f;
        roundBar.Visible = true;

        // Flanking team scores (Concept 01: CORAL 12, TEAL 9).
        CreateText("CORAL",
            HudAnchor.TopCenter, HudAnchor.TopCenter, -185, 64, 120, 20, 14, HudWeight.Bold, HudAlignment.Center,
            new Color(0.98f, 0.56f, 0.48f, 1.0f)).Visible = true;
        CreateText("12",
            HudAnchor.TopCenter, HudAnchor.TopCenter, -185, 84, 120, 46, 38, HudWeight.Bold, HudAlignment.Center,
            Color.White).Visible = true;

        CreateText("TEAL",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 185, 64, 120, 20, 14, HudWeight.Bold, HudAlignment.Center,
            new Color(0.35f, 0.88f, 0.72f, 1.0f)).Visible = true;
        CreateText("9",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 185, 84, 120, 46, 38, HudWeight.Bold, HudAlignment.Center,
            Color.White).Visible = true;
    }

    private void BuildModeSingleStack()
    {
        // Concept 09 segmented single-select Stack (Play / Build / Photo) on the broadcast layer.
        modePanel = broadcastLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 152,
            Width = 372,
            Height = 64,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        modePanel.Padding = 6f;
        modePanel.CornerRadius = 32f;
        modePanel.Background = new Color(0.08f, 0.10f, 0.13f, 0.78f);
        modePanel.BorderColor = new Color(1f, 1f, 1f, 0.45f);
        modePanel.BorderWidth = 1f;
        modePanel.Visible = true;

        modeStack = broadcastLayer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            Width = 340,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        modeStack.Parent = modePanel;
        modeStack.Orientation = HudStackOrientation.Horizontal;
        modeStack.Spacing = 6f;
        modeStack.AutoSize = true;
        modeStack.SelectionMode = HudSelectionMode.Single;
        modeStack.Visible = true;

        for (int i = 0; i < ModeNames.Length; ++i)
        {
            int idx = i;
            HudButton btn = broadcastLayer.CreateButton(new HudLayout
            {
                Width = 108,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = modeStack;
            btn.ChildOrder = i;
            btn.Text = ModeNames[i];
            btn.Icon = ModeIcons[i];
            btn.Style = HudButtonStyle.Secondary;
            btn.Visible = true;
            btn.SubscribeToClick(data => OnModeClick(idx, data));
            modeButtons[i] = btn;
        }

        // Initial canonical selection: Build (Concept 09).
        modeStack.SelectedButton = modeButtons[1];
        modeStack.SubscribeToSelectionChanged(OnModeSelectionChanged);
    }

    private void BuildSettingsSlider()
    {
        // Broadcast settings Slider centered slightly left so right-hand native Social panel stays clear.
        settingsPanel = broadcastLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = -110,
            OffsetY = 36,
            Width = 380,
            Height = 156,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        settingsPanel.Padding = 18f;
        settingsPanel.CornerRadius = 12f;
        settingsPanel.Visible = true;

        HudText hdr = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 344,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        hdr.Parent = settingsPanel;
        hdr.Text = "BROADCAST SETTINGS";
        hdr.FontSize = 14;
        hdr.Weight = HudWeight.Bold;
        hdr.Color = new Color(0.92f, 0.95f, 0.97f, 0.92f);
        hdr.Visible = true;

        volumeSlider = broadcastLayer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 28,
            Width = 344,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        volumeSlider.Parent = settingsPanel;
        volumeSlider.Axis = HudAxis.Horizontal;
        volumeSlider.SetRange(0f, 100f, 5f);
        volumeSlider.Value = 50f;
        volumeSlider.Text = "Volume";
        volumeSlider.Tooltip = "Broadcast settings slider (0-100, step 5)";
        volumeSlider.Enabled = true;
        volumeSlider.Visible = true;
        volumeSlider.SubscribeToValueChanged(OnVolumeSliderChanged);

        volumeCanonicalText = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 96,
            Width = 344,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        volumeCanonicalText.Parent = settingsPanel;
        volumeCanonicalText.Text = "Canonical: 50%";
        volumeCanonicalText.FontSize = 13;
        volumeCanonicalText.Color = new Color(0.76f, 0.84f, 0.90f, 0.95f);
        volumeCanonicalText.Visible = true;
    }

    private void BuildVoteRow()
    {
        CreateText("Vote for the next game",
            HudAnchor.BottomCenter, HudAnchor.BottomCenter, 0, -96, 360, 26, 16, HudWeight.Bold, HudAlignment.Center,
            Color.White).Visible = true;

        voteRow = new ButtonRow(broadcastLayer, new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -20,
            Width = 152,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        }, 12f);

        for (int i = 0; i < VoteNames.Length; ++i)
        {
            int choice = i;
            HudButton btn = voteRow.Add(VoteNames[i], data => OnVoteClick(choice, data), HudButtonStyle.Secondary);
            btn.AutoSize = true;
            btn.MinWidth = 128f;
            btn.Badge = "0";
            voteButtons[i] = btn;
        }
    }

    private void BuildReadyControls()
    {
        readySummaryText = CreateText("0 of 0 players ready",
            HudAnchor.BottomRight, HudAnchor.BottomRight, -24, -112, 240, 22, 14, HudWeight.Normal, HudAlignment.Right,
            Color.White);
        readySummaryText.Visible = true;

        readyProgress = broadcastLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -24,
            OffsetY = -94,
            Width = 240,
            Height = 6,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        readyProgress.FillColor = new Color(0.18f, 0.85f, 0.56f, 1.0f);
        readyProgress.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        readyProgress.Value = 0f;
        readyProgress.Visible = true;

        readyRow = new ButtonRow(broadcastLayer, new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -24,
            OffsetY = -20,
            Width = 136,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        }, 10f);
        leaveButton = readyRow.Add("Leave Round", OnLeaveRoundClick, HudButtonStyle.Quiet);
        readyButton = readyRow.Add("Ready", OnReadyClick, HudButtonStyle.Primary);
    }

    private void BuildExtrasStrip()
    {
        // Hidden by default; /extras on shows a compact broadcast Grid + Scroll for automation verification.
        extrasGrid = broadcastLayer.CreateGrid(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -24,
            OffsetY = -80,
            Width = 162,
            Height = 76,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        extrasGrid.Columns = 2;
        extrasGrid.CellWidth = 76f;
        extrasGrid.CellHeight = 76f;
        extrasGrid.Gap = 10f;
        extrasGrid.Visible = false;

        string[] cellNames = new[] { "Cell 0", "Cell 1" };
        for (int i = 0; i < cellNames.Length; ++i)
        {
            int idx = i;
            HudButton cell = broadcastLayer.CreateButton(new HudLayout
            {
                Width = 76,
                Height = 76,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            cell.Parent = extrasGrid;
            cell.ChildOrder = i;
            cell.Variant = HudButtonVariant.Slot;
            cell.Text = cellNames[i];
            cell.Badge = (i + 1).ToString();
            cell.Visible = true;
            cell.SubscribeToClick(data =>
            {
                ++extrasClickCounter;
                Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                    "GRID_CLICK#" + extrasClickCounter + " session=" + data.SessionId +
                    " agent=" + data.AgentId + " cell=" + idx +
                    " source=" + data.Source + " seq=" + data.Sequence);
            });
        }

        extrasScroll = broadcastLayer.CreateScroll(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -24,
            OffsetY = 56,
            Width = 180,
            Height = 120,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        extrasScroll.Axis = HudAxis.Vertical;
        extrasScroll.Padding = 0f;
        extrasScroll.Visible = false;

        HudStack scrollStack = broadcastLayer.CreateStack(new HudLayout
        {
            Width = 152,
            Height = 232,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        scrollStack.Parent = extrasScroll;
        scrollStack.Orientation = HudStackOrientation.Vertical;
        scrollStack.Spacing = 8f;
        scrollStack.AutoSize = true;
        scrollStack.Visible = true;

        for (int i = 0; i < 4; ++i)
        {
            int idx = i;
            HudButton item = broadcastLayer.CreateButton(new HudLayout
            {
                Width = 152,
                Height = 48,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            item.Parent = scrollStack;
            item.ChildOrder = i;
            item.Text = "Scroll " + (i + 1).ToString();
            item.Style = HudButtonStyle.Secondary;
            item.Visible = true;
            item.SubscribeToClick(data =>
            {
                ++extrasClickCounter;
                Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                    "SCROLL_CLICK#" + extrasClickCounter + " session=" + data.SessionId +
                    " agent=" + data.AgentId + " item=" + (idx + 1) +
                    " source=" + data.Source + " seq=" + data.Sequence);
            });
        }
    }

    private void OnVoteClick(int choice, HudClickData data)
    {
        ++voteEventCounter;
        SessionId session = data.SessionId;
        activeSessions.Add(session);

        int previous;
        if (sessionVotes.TryGetValue(session, out previous))
        {
            if (previous == choice)
            {
                voteCounts[choice] = Math.Max(0, voteCounts[choice] - 1);
                sessionVotes.Remove(session);
            }
            else
            {
                voteCounts[previous] = Math.Max(0, voteCounts[previous] - 1);
                voteCounts[choice] += 1;
                sessionVotes[session] = choice;
            }
        }
        else
        {
            voteCounts[choice] += 1;
            sessionVotes[session] = choice;
        }

        if (!deferVoteTotals)
        {
            RefreshVoteBadges();
        }

        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "VOTE_CLICK#" + voteEventCounter + " session=" + session + " agent=" + data.AgentId +
            " choice=" + VoteNames[choice] +
            " counts=[" + voteCounts[0] + "," + voteCounts[1] + "," + voteCounts[2] + "]" +
            " deferred=" + deferVoteTotals +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnReadyClick(HudClickData data)
    {
        ++readyEventCounter;
        SessionId session = data.SessionId;
        activeSessions.Add(session);
        bool isReady;
        if (readySessions.Contains(session))
        {
            readySessions.Remove(session);
            isReady = false;
        }
        else
        {
            readySessions.Add(session);
            isReady = true;
        }
        RefreshReadySummary();
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "READY_CLICK#" + readyEventCounter + " session=" + session + " agent=" + data.AgentId +
            " isReady=" + isReady + " readyCount=" + readySessions.Count + " total=" + activeSessions.Count +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnLeaveRoundClick(HudClickData data)
    {
        ++readyEventCounter;
        SessionId session = data.SessionId;
        readySessions.Remove(session);
        int previous;
        if (sessionVotes.TryGetValue(session, out previous))
        {
            voteCounts[previous] = Math.Max(0, voteCounts[previous] - 1);
            sessionVotes.Remove(session);
            if (!deferVoteTotals) RefreshVoteBadges();
        }
        RefreshReadySummary();
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "LEAVE_CLICK#" + readyEventCounter + " session=" + session + " agent=" + data.AgentId +
            " readyCount=" + readySessions.Count + " total=" + activeSessions.Count +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnModeClick(int idx, HudClickData data)
    {
        ++modeEventCounter;
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "MODE_CLICK#" + modeEventCounter + " session=" + data.SessionId + " agent=" + data.AgentId +
            " mode=" + ModeNames[idx] + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnModeSelectionChanged(HudSelectionChangedData data)
    {
        // Intentionally do NOT write modeStack.SelectedButton here so selection stays player-local.
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "MODE_SELECTION session=" + data.SessionId + " agent=" + data.AgentId +
            " stack=" + data.StackId + " selectedId=" + data.SelectedElementId +
            " rev=" + data.SelectionRevision + " seq=" + data.Sequence);
    }

    private void OnVolumeSliderChanged(HudValueChangedData data)
    {
        ++sliderEventCounter;
        // Intentionally do NOT write volumeSlider.Value here so each player's preview stays local.
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "SLIDER_EVENT#" + sliderEventCounter +
            " phase=" + (data.IsFinal ? "Commit" : "Change") +
            " session=" + data.SessionId + " agent=" + data.AgentId +
            " value=" + data.Value.ToString("0.##") +
            " gesture=" + data.GestureId + " rev=" + data.InputRevision +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnDismissed(HudDismissedData data)
    {
        // Broadcast dismissal reports only the acting session and never hides the shared layer.
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "DISMISSED session=" + data.SessionId + " agent=" + data.AgentId +
            " layer=" + data.LayerId + " reason=" + data.Reason + " seq=" + data.Sequence);
    }

    private void OnUserAdded(UserData data)
    {
        activeSessions.Add(data.User);
        RefreshReadySummary();
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "USER_ADDED session=" + data.User + " activeCount=" + activeSessions.Count);
    }

    private void OnUserRemoved(UserData data)
    {
        activeSessions.Remove(data.User);
        readySessions.Remove(data.User);
        int previous;
        if (sessionVotes.TryGetValue(data.User, out previous))
        {
            voteCounts[previous] = Math.Max(0, voteCounts[previous] - 1);
            sessionVotes.Remove(data.User);
            if (!deferVoteTotals) RefreshVoteBadges();
        }
        RefreshReadySummary();
        Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
            "USER_REMOVED session=" + data.User + " activeCount=" + activeSessions.Count);
    }

    private void OnChatMessage(ChatData data)
    {
        if (data == null || string.IsNullOrEmpty(data.Message)) return;
        string msg = data.Message.Trim();
        if (!msg.StartsWith("/")) return;

        string[] parts = msg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        string cmd = parts[0].ToLowerInvariant();

        if (cmd == "/reset")
        {
            int targetIdx = 1; // Default canonical reset: Build
            if (parts.Length >= 2)
            {
                string arg = parts[1].ToLowerInvariant();
                if (arg == "play") targetIdx = 0;
                else if (arg == "build") targetIdx = 1;
                else if (arg == "photo") targetIdx = 2;
            }
            modeStack.SelectedButton = modeButtons[targetIdx];
            Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                "CANONICAL_RESET session=" + data.SourceId + " target=" + ModeNames[targetIdx]);
        }
        else if (cmd == "/slider-set" && parts.Length >= 2)
        {
            float val;
            if (float.TryParse(parts[1], out val) && !float.IsNaN(val) && !float.IsInfinity(val))
            {
                float clamped = Math.Max(0f, Math.Min(100f, val));
                volumeSlider.Value = clamped;
                volumeCanonicalText.Text = string.Format("Canonical: {0:0}%", volumeSlider.Value);
                Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                    "CANONICAL_SLIDER session=" + data.SourceId +
                    " value=" + volumeSlider.Value.ToString("0.##"));
            }
        }
        else if (cmd == "/vote-defer" && parts.Length >= 2)
        {
            deferVoteTotals = parts[1].Equals("on", StringComparison.OrdinalIgnoreCase);
            Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                "VOTE_DEFER session=" + data.SourceId + " deferred=" + deferVoteTotals);
        }
        else if (cmd == "/vote-flush")
        {
            deferVoteTotals = false;
            RefreshVoteBadges();
            Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                "VOTE_FLUSH session=" + data.SourceId +
                " counts=[" + voteCounts[0] + "," + voteCounts[1] + "," + voteCounts[2] + "]");
        }
        else if (cmd == "/vote-reset")
        {
            sessionVotes.Clear();
            for (int i = 0; i < voteCounts.Length; ++i) voteCounts[i] = 0;
            RefreshVoteBadges();
            Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                "VOTE_RESET session=" + data.SourceId + " counts=[0,0,0]");
        }
        else if (cmd == "/extras" && parts.Length >= 2)
        {
            bool show = parts[1].Equals("on", StringComparison.OrdinalIgnoreCase);
            extrasGrid.Visible = show;
            extrasScroll.Visible = show;
            Log.Write(LogLevel.Info, "HudPartyBroadcastDemo",
                "EXTRAS session=" + data.SourceId + " visible=" + show);
        }
    }

    private void RefreshVoteBadges()
    {
        for (int i = 0; i < voteButtons.Length; ++i)
        {
            if (voteButtons[i] != null)
            {
                voteButtons[i].Badge = voteCounts[i].ToString();
            }
        }
    }

    private void RefreshReadySummary()
    {
        int total = activeSessions.Count;
        int ready = readySessions.Count;
        if (readySummaryText != null)
        {
            readySummaryText.Text = ready + " of " + total + " players ready";
        }
        if (readyProgress != null)
        {
            readyProgress.Value = total > 0 ? Math.Min(1f, (float)ready / total) : 0f;
        }
    }

    private HudText CreateText(string text, HudAnchor anchor, HudAnchor pivot,
        float x, float y, float w, float h, float fontSize, HudWeight weight, HudAlignment alignment, Color color)
    {
        HudText el = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = anchor,
            Pivot = pivot,
            OffsetX = x,
            OffsetY = y,
            Width = w,
            Height = h,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        el.Text = text;
        el.FontSize = fontSize;
        el.Weight = weight;
        el.Alignment = alignment;
        el.Color = color;
        return el;
    }
}
