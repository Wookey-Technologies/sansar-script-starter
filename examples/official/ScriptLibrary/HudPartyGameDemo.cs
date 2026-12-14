/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>Party-game HUD demo combining Concept 01 (countdown, team scores, three-way vote row, Ready/Leave Round)
/// with Concept 09's text-only bottom action row and right-side vertical menu via ButtonRow, ButtonMenu, and ForEveryPlayer.</summary>
/// <remarks>Each player receives private buttons via Stack-backed ButtonRow/ButtonMenu kits; votes and ready counts are shared
/// game state pushed into every active player's labels. Passive Text and Progress elements remain click-through.</remarks>
public class HudPartyGameDemo : SceneObjectScript
{
    private static readonly string[] VoteNames = new[] { "Tag", "Hide & Seek", "Freeze Dance" };

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal HudLayer Layer;
        internal ButtonRow VoteRow;
        internal ButtonRow ReadyRow;
        internal ButtonMenu SideMenu;
        internal IEventSubscription DismissSub;
        internal HudButton[] VoteButtons = new HudButton[3];
        internal HudButton LeaveButton;
        internal HudButton ReadyButton;
        internal HudButton[] MenuButtons = new HudButton[4];
        internal int VoteIndex = -1;
        internal bool IsReady;
        internal int SelectedMenuIndex = 1; // "Shop" selected initially like concept 09
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private readonly int[] voteCounts = new int[3];
    private ForEveryPlayer perPlayer;
    private HudLayer scoreboardLayer;
    private HudText readySummaryText;
    private HudProgress readyProgress;
    private int clickCounter;

    /// <summary>Initializes the broadcast passive scoreboard and per-player private HUD kits.</summary>
    public override void Init()
    {
        // Both broadcast and private kit layers share this script owner default.
        ScenePrivate.Hud.SetTheme(HudTheme.Native);
        BuildBroadcastScoreboard();
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        perPlayer = new ForEveryPlayer(ScenePrivate, "party-game-controls", BuildPlayerControls);
        Log.Write(LogLevel.Info, "HudPartyGameDemo", "Initialized party game HUD demo");
    }

    private void BuildBroadcastScoreboard()
    {
        scoreboardLayer = ScenePrivate.Hud.CreateLayer("party-scoreboard");

        // Top-center round heading, countdown, and progress bar (Concept 01)
        HudText roundLabel = CreateText(scoreboardLayer, "ROUND 3 OF 5",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 0, 14, 280, 24, 14, HudWeight.Bold, HudAlignment.Center,
            new Color(0.92f, 0.95f, 0.97f, 0.92f));
        roundLabel.Visible = true;

        HudText timer = CreateText(scoreboardLayer, "",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 0, 34, 240, 56, 46, HudWeight.Bold, HudAlignment.Center,
            Color.White);
        timer.Countdown(300, HudTimeFormat.MinutesSeconds, "", "");
        timer.Visible = true;

        HudProgress roundBar = scoreboardLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 92,
            Width = 260,
            Height = 6,
            SafeArea = HudSafeArea.CriticalSafe,
        });
        roundBar.FillColor = new Color(0.106f, 0.741f, 0.816f, 1.0f);
        roundBar.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        roundBar.Value = 0.62f;
        roundBar.Visible = true;

        // Team scores flanking the countdown (Concept 01: CORAL 12, TEAL 9)
        CreateText(scoreboardLayer, "CORAL",
            HudAnchor.TopCenter, HudAnchor.TopCenter, -185, 18, 120, 22, 14, HudWeight.Bold, HudAlignment.Center,
            new Color(0.98f, 0.56f, 0.48f, 1.0f)).Visible = true;
        CreateText(scoreboardLayer, "12",
            HudAnchor.TopCenter, HudAnchor.TopCenter, -185, 38, 120, 48, 38, HudWeight.Bold, HudAlignment.Center,
            Color.White).Visible = true;

        CreateText(scoreboardLayer, "TEAL",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 185, 18, 120, 22, 14, HudWeight.Bold, HudAlignment.Center,
            new Color(0.35f, 0.88f, 0.72f, 1.0f)).Visible = true;
        CreateText(scoreboardLayer, "9",
            HudAnchor.TopCenter, HudAnchor.TopCenter, 185, 38, 120, 48, 38, HudWeight.Bold, HudAlignment.Center,
            Color.White).Visible = true;

        // Passive heading above the vote row (Concept 01)
        CreateText(scoreboardLayer, "Vote for the next game",
            HudAnchor.BottomCenter, HudAnchor.BottomCenter, 0, -104, 360, 26, 16, HudWeight.Bold, HudAlignment.Center,
            Color.White).Visible = true;

        // Bottom-right ready summary + progress bar (Concept 01)
        readySummaryText = CreateText(scoreboardLayer, "0 of 0 players ready",
            HudAnchor.BottomRight, HudAnchor.BottomRight, -24, -120, 260, 24, 14, HudWeight.Normal, HudAlignment.Right,
            Color.White);
        readySummaryText.Visible = true;

        readyProgress = scoreboardLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -24,
            OffsetY = -102,
            Width = 260,
            Height = 6,
            SafeArea = HudSafeArea.CriticalSafe,
        });
        readyProgress.FillColor = new Color(0.18f, 0.85f, 0.56f, 1.0f);
        readyProgress.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        readyProgress.Value = 0f;
        readyProgress.Visible = true;
    }

    private void BuildPlayerControls(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var player = new PlayerState { Session = session, Layer = layer };

        // 1. Three-way vote row (Concept 01 + Concept 09 horizontal ButtonRow at BottomCenter, spacing 12)
        player.VoteRow = new ButtonRow(layer, new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -24,
            Width = 176,
            Height = 66,
            SafeArea = HudSafeArea.CriticalSafe,
        }, 12f);
        for (int i = 0; i < 3; ++i)
        {
            int choice = i;
            player.VoteButtons[i] = player.VoteRow.Add(
                FormatVoteLabel(choice),
                data => OnVoteClick(session, choice, data),
                HudButtonStyle.Secondary);
        }

        // 2. Bottom-right Leave Round (Quiet) + Ready (Primary) row (Concept 01)
        player.ReadyRow = new ButtonRow(layer, new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -24,
            OffsetY = -24,
            Width = 148,
            Height = 66,
            SafeArea = HudSafeArea.CriticalSafe,
        }, 10f);
        player.LeaveButton = player.ReadyRow.Add("Leave Round", data => OnLeaveRoundClick(session, data), HudButtonStyle.Quiet);
        player.ReadyButton = player.ReadyRow.Add("Ready", data => OnReadyClick(session, data), HudButtonStyle.Primary);

        // 3. Right-side vertical menu (Concept 09 text-only ButtonMenu at CenterRight, spacing 10)
        CreateText(layer, "GAME MENU",
            HudAnchor.CenterRight, HudAnchor.CenterRight, -24, -168, 176, 22, 13, HudWeight.Bold, HudAlignment.Left,
            new Color(0.92f, 0.95f, 0.97f, 0.92f)).Visible = true;

        player.SideMenu = new ButtonMenu(layer, new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -24,
            OffsetY = 0,
            Width = 176,
            Height = 66,
            SafeArea = HudSafeArea.CriticalSafe,
        }, 10f);
        player.MenuButtons[0] = player.SideMenu.Add("Resume", data => OnMenuClick(session, 0, data), HudButtonStyle.Primary);
        player.MenuButtons[1] = player.SideMenu.Add("Shop", data => OnMenuClick(session, 1, data), HudButtonStyle.Secondary);
        player.MenuButtons[2] = player.SideMenu.Add("Game settings", data => OnMenuClick(session, 2, data), HudButtonStyle.Secondary);
        player.MenuButtons[3] = player.SideMenu.Add("Leave game", data => OnLeaveRoundClick(session, data), HudButtonStyle.Caution);
        player.MenuButtons[1].Selected = true;
        player.DismissSub = layer.SubscribeToDismissed(data => OnDismissed(session, data));

        players[session] = player;
        RefreshSharedLabels();
        Log.Write(LogLevel.Info, "HudPartyGameDemo", "Built private HUD for session=" + session + " activePlayers=" + players.Count);
    }

    private void OnVoteClick(SessionId session, int choice, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;

        int previous = player.VoteIndex;
        if (previous == choice)
        {
            voteCounts[choice] = Math.Max(0, voteCounts[choice] - 1);
            player.VoteIndex = -1;
        }
        else
        {
            if (previous >= 0) voteCounts[previous] = Math.Max(0, voteCounts[previous] - 1);
            voteCounts[choice] += 1;
            player.VoteIndex = choice;
        }

        for (int i = 0; i < 3; ++i)
        {
            player.VoteButtons[i].Selected = (player.VoteIndex == i);
        }

        RefreshSharedLabels();
        Log.Write(LogLevel.Info, "HudPartyGameDemo",
            "CLICK#" + clickCounter + " vote session=" + session + " choice=" + VoteNames[choice] +
            " counts=[" + voteCounts[0] + "," + voteCounts[1] + "," + voteCounts[2] +
            "] source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnReadyClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;

        player.IsReady = !player.IsReady;
        player.ReadyButton.Selected = player.IsReady;
        player.ReadyButton.Text = player.IsReady ? "Ready!" : "Ready";
        RefreshSharedLabels();
        Log.Write(LogLevel.Info, "HudPartyGameDemo",
            "CLICK#" + clickCounter + " ready session=" + session + " isReady=" + player.IsReady +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnMenuClick(SessionId session, int index, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;

        player.SelectedMenuIndex = index;
        for (int i = 0; i < 3; ++i)
        {
            player.MenuButtons[i].Selected = (i == index);
        }
        Log.Write(LogLevel.Info, "HudPartyGameDemo",
            "CLICK#" + clickCounter + " menu session=" + session + " item=" + index +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnLeaveRoundClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;

        RemovePlayerState(session, true);
        Log.Write(LogLevel.Info, "HudPartyGameDemo",
            "CLICK#" + clickCounter + " leave_round session=" + session + " remainingPlayers=" + players.Count +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnDismissed(SessionId session, HudDismissedData data)
    {
        if (data.SessionId != session) return;
        Log.Write(LogLevel.Info, "HudPartyGameDemo",
            "DISMISSED session=" + session + " layer=" + data.LayerId + " reason=" + data.Reason + " seq=" + data.Sequence);
    }

    private void OnUserRemoved(UserData data)
    {
        RemovePlayerState(data.User, false);
        Log.Write(LogLevel.Info, "HudPartyGameDemo", "User removed session=" + data.User + " remainingPlayers=" + players.Count);
    }

    private void RemovePlayerState(SessionId session, bool disposeLayer)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player)) return;
        players.Remove(session);
        if (player.VoteIndex >= 0)
        {
            voteCounts[player.VoteIndex] = Math.Max(0, voteCounts[player.VoteIndex] - 1);
            player.VoteIndex = -1;
        }
        if (disposeLayer)
        {
            if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
            if (player.VoteRow != null) player.VoteRow.Dispose();
            if (player.ReadyRow != null) player.ReadyRow.Dispose();
            if (player.SideMenu != null) player.SideMenu.Dispose();
            if (player.Layer != null) player.Layer.Dispose();
        }
        RefreshSharedLabels();
    }

    private string FormatVoteLabel(int choice)
    {
        return VoteNames[choice] + " (" + voteCounts[choice] + ")";
    }

    private void RefreshSharedLabels()
    {
        int total = players.Count;
        int ready = 0;
        foreach (PlayerState player in players.Values)
        {
            if (player.IsReady) ++ready;
            for (int i = 0; i < 3; ++i)
            {
                if (player.VoteButtons[i] != null)
                {
                    player.VoteButtons[i].Text = FormatVoteLabel(i);
                }
            }
        }
        if (readySummaryText != null)
        {
            readySummaryText.Text = ready + " of " + total + " players ready";
        }
        if (readyProgress != null)
        {
            readyProgress.Value = total > 0 ? (float)ready / total : 0f;
        }
    }

    private static HudText CreateText(HudLayer layer, string text, HudAnchor anchor, HudAnchor pivot,
        float x, float y, float w, float h, float fontSize, HudWeight weight, HudAlignment alignment, Color color)
    {
        HudText el = layer.CreateText(new HudLayout
        {
            Anchor = anchor,
            Pivot = pivot,
            OffsetX = x,
            OffsetY = y,
            Width = w,
            Height = h,
            SafeArea = HudSafeArea.CriticalSafe,
        });
        el.Text = text;
        el.FontSize = fontSize;
        el.Weight = weight;
        el.Alignment = alignment;
        el.Color = color;
        return el;
    }
}
