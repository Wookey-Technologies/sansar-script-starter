/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>M4e curated HUD sounds exit demo built strictly from public Sansar.Simulation HUD APIs
/// and ScriptLibrary.Hud kits.</summary>
/// <remarks>Exercises:
/// (1) Concept 01 (always-visible shared broadcast layer m4e-broadcast-round): round header, live
///     countdown, team scores, progress bar, three-way vote row (Tag / Hide &amp; Seek / Freeze Dance),
///     and Ready / Leave Round controls so two clients can click concurrently and prove sounds play
///     locally for the acting client only;
/// (2) Concept 05 (/mode sheet, default): four-theme state sheet panel (Native, Fantasy, Racing, Cozy;
///     Primary / Secondary / Quiet / Caution / Disabled Buttons plus Target Slider and Target Scroll)
///     with interactive Hover and Activate sound selector rows covering every HudSound value and a
///     live readout label;
/// (3) Concept 09 (/mode controls): segmented Single-select Stack, vertical icon-only palette,
///     vertical Game Menu, horizontal Action Row with shortcut chips, and labelled Sliders using
///     varied curated sound pairs including Default and Silent;
/// (4) Concept 10 (/mode inventory): scrolling InventoryGrid (scrollbar page uses HudSound.Page)
///     with drag/drop onto separate Equipment targets (Head=Confirm, Hand=ClickLarge, Back=Silent)
///     proving drops use the target slot's activate sound.
///
/// Chat commands (sender-local for private layers; /vote-reset affects the shared broadcast layer):
///   /theme native|fantasy|racing|cozy
///   /mode sheet|controls|inventory
///   /sound &lt;hover&gt; &lt;activate&gt;
///   /sound &lt;all|button|slider|scroll&gt; &lt;hover&gt; &lt;activate&gt;
///   /reset
///   /vote-reset  (shared broadcast vote counts and canonical selection)</remarks>
public class HudSoundsDemo : SceneObjectScript
{
    private const string ModeSheet = "sheet";
    private const string ModeControls = "controls";
    private const string ModeInventory = "inventory";

    private static readonly HudSound[] AllSounds = new[]
    {
        HudSound.Default,
        HudSound.Silent,
        HudSound.ClickSmall,
        HudSound.ClickLarge,
        HudSound.Hover,
        HudSound.Confirm,
        HudSound.Page,
    };

    private static readonly string[] SoundShortLabels = new[]
    {
        "Default", "Silent", "ClickSmall", "ClickLarge", "Hover", "Confirm", "Page"
    };

    private static readonly string[] ThemeNames = new[] { "Native", "Fantasy", "Racing", "Cozy" };
    private static readonly string[] VoteNames = new[] { "Tag", "Hide & Seek", "Freeze Dance" };
    private static readonly string[] SegLabels = new[] { "Play", "Build", "Photo" };
    private static readonly string[] SegIcons = new[] { "play", "box", "photo" };
    private static readonly string[] PaletteIcons = new[] { "grid", "target", "eye", "settings" };
    private static readonly string[] PaletteNames = new[] { "Grid", "Target", "Preview", "Prefs" };
    private static readonly string[] MenuLabels = new[] { "Resume", "Shop", "Game settings", "Leave game" };
    private static readonly string[] MenuIcons = new[] { "play", "shop", "settings", "leave" };
    private static readonly string[] ActionLabels = new[] { "Place", "Paint", "Move", "Rotate", "Remove" };
    private static readonly string[] ActionIcons = new[] { "box", "brush", "hand", "rotate", "remove" };
    private static readonly HudShortcut[] ActionShortcuts = new[]
    {
        HudShortcut.Action1, HudShortcut.Action2, HudShortcut.Action3, HudShortcut.Action4, HudShortcut.Action5
    };

    private sealed class EquipSlotUi
    {
        internal string SlotId;
        internal string Title;
        internal string RuleHint;
        internal HudButton Button;
        internal HudText ItemName;
        internal InventoryItem Equipped;
        internal HudSound HoverSound;
        internal HudSound ActivateSound;
    }

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal AgentPrivate Agent;
        internal HudLayer Layer;
        internal HudLayer EquipLayer;
        internal IEventSubscription DismissSub;
        internal IEventSubscription EquipDismissSub;
        internal readonly List<IEventSubscription> Subs = new List<IEventSubscription>();

        internal string Mode = ModeSheet;
        internal string ThemeName = "Native";

        // Target sound selections (independent per control kind; default Default/Default).
        internal HudSound ButtonHover = HudSound.Default;
        internal HudSound ButtonActivate = HudSound.Default;
        internal HudSound SliderHover = HudSound.Default;
        internal HudSound SliderActivate = HudSound.Default;
        internal HudSound ScrollHover = HudSound.Default;
        internal HudSound ScrollActivate = HudSound.Default;

        // Mode 1: Concept 05 state sheet + sound selector
        internal HudPanel SheetPanel;
        internal HudText SheetThemeBadge;
        internal HudText SoundReadout;
        internal readonly List<HudButton> SheetTargetButtons = new List<HudButton>();
        internal HudSlider SheetSlider;
        internal HudText SheetSliderEcho;
        internal HudScroll SheetScroll;
        internal HudText SheetStatus;
        internal float SheetSliderValue = 50f;

        // Mode 2: Concept 09 controls + labelled Sliders
        internal HudPanel SegPanel;
        internal HudStack SegStack;
        internal HudStack PaletteStack;
        internal HudText MenuHeader;
        internal HudStack MenuStack;
        internal HudStack ActionStack;
        internal HudPanel SliderPanel;
        internal HudSlider MusicSlider;
        internal HudSlider SilentSlider;
        internal HudText SliderEcho;
        internal HudText ControlsStatus;
        internal float MusicVolume = 50f;
        internal float SilentPitch = 50f;
        internal int SegIndex = 1;

        // Mode 3: Concept 10 scrolling inventory + equipment drop slots
        internal InventoryGrid Inventory;
        internal HudPanel EquipPanel;
        internal HudText EquipStatus;
        internal readonly List<InventoryItem> Items = new List<InventoryItem>();
        internal readonly Dictionary<string, string> ItemTags = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly Dictionary<string, EquipSlotUi> EquipSlots = new Dictionary<string, EquipSlotUi>(StringComparer.Ordinal);
        internal int Coins = 112;
        internal int Gems = 3;

        internal bool Disposed;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private ForEveryPlayer perPlayer;

    // Shared broadcast layer (Concept 01 round header + three-way vote + Ready/Leave Round).
    private HudLayer broadcastLayer;
    private HudPanel broadcastPanel;
    private HudStack voteStack;
    private readonly HudButton[] voteButtons = new HudButton[3];
    private readonly int[] voteCounts = new[] { 3, 4, 1 };
    private readonly Dictionary<SessionId, int> sessionVotes = new Dictionary<SessionId, int>();
    private readonly HashSet<SessionId> readySessions = new HashSet<SessionId>();
    private HudText readyCountText;
    private HudProgress roundProgress;
    private readonly List<IEventSubscription> broadcastSubs = new List<IEventSubscription>();

    private int clickSeq;
    private int selectSeq;
    private int sliderSeq;
    private int moveSeq;
    private int equipSeq;
    private int dismissSeq;
    private int soundChangeSeq;

    /// <summary>Initializes the Concept 01 shared broadcast layer and per-player sound demos.</summary>
    public override void Init()
    {
        BuildSharedBroadcastRoundPanel();
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        perPlayer = new ForEveryPlayer(ScenePrivate, "m4e-sounds", OnPlayerReady);
        Log.Write(LogLevel.Info, "HudSoundsDemo", "Initialized M4e curated HUD sounds demo");
    }

    // ---- Concept 01: Shared Broadcast Round Panel & Three-Way Vote ----
    private void BuildSharedBroadcastRoundPanel()
    {
        broadcastLayer = ScenePrivate.Hud.CreateLayer("m4e-broadcast-round");
        broadcastLayer.SetTheme(HudTheme.Native);

        // Placed at TopLeft below the 56 px top mode chip and clear of the 96 px left nav rail.
        broadcastPanel = broadcastLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 16,
            OffsetY = 64,
            Width = 664,
            Height = 172,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastPanel.ChildOrder = 0;
        broadcastPanel.InheritTheme();
        broadcastPanel.Visible = true;

        HudText header = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 340,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        header.Parent = broadcastPanel;
        header.FontSize = 13;
        header.Weight = HudWeight.Bold;
        header.Text = "ROUND 3 OF 5  ·  CORAL 12  ·  TEAL 9";
        header.Visible = true;

        HudText timer = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 0,
            Width = 100,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        timer.Parent = broadcastPanel;
        timer.FontSize = 20;
        timer.Weight = HudWeight.Bold;
        timer.Alignment = HudAlignment.Right;
        timer.Countdown(300, HudTimeFormat.MinutesSeconds, "", "");
        timer.Visible = true;

        roundProgress = broadcastLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 28,
            Width = 632,
            Height = 6,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        roundProgress.Parent = broadcastPanel;
        roundProgress.Value = 0.62f;
        roundProgress.Visible = true;

        readyCountText = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 40,
            Width = 632,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        readyCountText.Parent = broadcastPanel;
        readyCountText.FontSize = 12;
        readyCountText.Text = "Vote for the next game  ·  0 players ready (shared broadcast)";
        readyCountText.Visible = true;

        // Single horizontal container holding vote row + action row with an explicit gap.
        HudStack controlsRow = broadcastLayer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 66,
            Width = 624,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        controlsRow.Parent = broadcastPanel;
        controlsRow.Orientation = HudStackOrientation.Horizontal;
        controlsRow.CrossAlignment = HudCrossAlignment.Center;
        controlsRow.Spacing = 12f;
        controlsRow.AutoSize = true;
        controlsRow.Visible = true;

        // Three-way vote row (Single-select Stack)
        voteStack = broadcastLayer.CreateStack(new HudLayout
        {
            Width = 426,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        voteStack.Parent = controlsRow;
        voteStack.ChildOrder = 0;
        voteStack.Orientation = HudStackOrientation.Horizontal;
        voteStack.Spacing = 8f;
        voteStack.SelectionMode = HudSelectionMode.Single;
        voteStack.AutoSize = true;
        voteStack.Visible = true;

        HudSound[] voteHover = new[] { HudSound.Default, HudSound.Hover, HudSound.ClickSmall };
        HudSound[] voteActivate = new[] { HudSound.Default, HudSound.Confirm, HudSound.ClickLarge };
        float[] voteMinWidths = new[] { 92f, 152f, 166f };

        for (int i = 0; i < VoteNames.Length; ++i)
        {
            int idx = i;
            string label = VoteNames[i];
            HudButton btn = broadcastLayer.CreateButton(new HudLayout
            {
                Width = voteMinWidths[i],
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = voteStack;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Badge = voteCounts[i].ToString();
            btn.Style = HudButtonStyle.Secondary;
            btn.AutoSize = true;
            btn.MinWidth = voteMinWidths[i];
            btn.SetSounds(voteHover[i], voteActivate[i]);
            btn.Visible = true;
            voteButtons[i] = btn;

            broadcastSubs.Add(btn.SubscribeToClick(data => OnBroadcastVoteClick(idx, data)));
        }
        voteStack.SelectedButton = voteButtons[1];
        broadcastSubs.Add(voteStack.SubscribeToSelectionChanged(data =>
        {
            ++selectSeq;
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "SELECT_CHANGED#" + selectSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=broadcast stack=VoteRow elem=" + data.SelectedElementId +
                " rev=" + data.SelectionRevision + " seq=" + data.Sequence);
        }));

        // Ready + Leave Round on the right side of the shared controls row
        HudStack actionRow = broadcastLayer.CreateStack(new HudLayout
        {
            Width = 186,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        actionRow.Parent = controlsRow;
        actionRow.ChildOrder = 1;
        actionRow.Orientation = HudStackOrientation.Horizontal;
        actionRow.Spacing = 6f;
        actionRow.AutoSize = true;
        actionRow.Visible = true;

        HudButton leaveBtn = broadcastLayer.CreateButton(new HudLayout
        {
            Width = 84,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        leaveBtn.Parent = actionRow;
        leaveBtn.ChildOrder = 0;
        leaveBtn.Text = "Leave";
        leaveBtn.Style = HudButtonStyle.Quiet;
        leaveBtn.AutoSize = true;
        leaveBtn.MinWidth = 84f;
        leaveBtn.SetSounds(HudSound.Default, HudSound.ClickSmall);
        leaveBtn.Visible = true;
        broadcastSubs.Add(leaveBtn.SubscribeToClick(data =>
        {
            readySessions.Remove(data.SessionId);
            RefreshBroadcastSummary();
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=broadcast target=LeaveRound source=" + data.Source + " seq=" + data.Sequence);
        }));

        HudButton readyBtn = broadcastLayer.CreateButton(new HudLayout
        {
            Width = 96,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        readyBtn.Parent = actionRow;
        readyBtn.ChildOrder = 1;
        readyBtn.Text = "Ready";
        readyBtn.Style = HudButtonStyle.Primary;
        readyBtn.AutoSize = true;
        readyBtn.MinWidth = 96f;
        readyBtn.SetSounds(HudSound.Default, HudSound.Confirm);
        readyBtn.Visible = true;
        broadcastSubs.Add(readyBtn.SubscribeToClick(data =>
        {
            if (readySessions.Contains(data.SessionId)) readySessions.Remove(data.SessionId);
            else readySessions.Add(data.SessionId);
            RefreshBroadcastSummary();
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=broadcast target=Ready ready=" + readySessions.Contains(data.SessionId) +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        broadcastSubs.Add(broadcastLayer.SubscribeToDismissed(data =>
        {
            ++dismissSeq;
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "DISMISSED#" + dismissSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=broadcast reason=" + data.Reason + " seq=" + data.Sequence);
        }));
    }

    private void OnBroadcastVoteClick(int idx, HudClickData data)
    {
        int prev;
        if (sessionVotes.TryGetValue(data.SessionId, out prev))
        {
            if (prev != idx)
            {
                if (prev >= 0 && prev < voteCounts.Length && voteCounts[prev] > 0) --voteCounts[prev];
                ++voteCounts[idx];
                sessionVotes[data.SessionId] = idx;
            }
        }
        else
        {
            ++voteCounts[idx];
            sessionVotes[data.SessionId] = idx;
        }
        for (int i = 0; i < voteButtons.Length; ++i)
        {
            if (voteButtons[i] != null) voteButtons[i].Badge = voteCounts[i].ToString();
        }
        ++clickSeq;
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " scope=broadcast target=Vote:" + VoteNames[idx] + " total=" + voteCounts[idx] +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void RefreshBroadcastSummary()
    {
        if (readyCountText != null)
        {
            readyCountText.Text = "Vote for the next game  ·  " + readySessions.Count + " player(s) ready (shared broadcast)";
        }
    }

    // ---- Per-Player Setup & Cleanup ----
    private void OnPlayerReady(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var player = new PlayerState
        {
            Session = session,
            Agent = agent,
            Layer = layer,
            Mode = ModeSheet,
            ThemeName = "Native",
        };
        try
        {
            layer.SetTheme(HudTheme.Native);
            player.EquipLayer = agent.Client.UI.Hud.CreateLayer("m4e-equip");
            player.EquipLayer.SetTheme(HudTheme.Native);

            player.DismissSub = layer.SubscribeToDismissed(data =>
            {
                if (data.SessionId != session) return;
                ++dismissSeq;
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "DISMISSED#" + dismissSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private layer=main reason=" + data.Reason + " seq=" + data.Sequence);
            });
            player.EquipDismissSub = player.EquipLayer.SubscribeToDismissed(data =>
            {
                if (data.SessionId != session) return;
                ++dismissSeq;
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "DISMISSED#" + dismissSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private layer=equip reason=" + data.Reason + " seq=" + data.Sequence);
            });

            players[session] = player;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "PLAYER_READY session=" + session + " mode=" + player.Mode + " theme=" + player.ThemeName);
        }
        catch (Exception ex)
        {
            CleanupPlayerState(player, disposeMainLayer: true);
            players.Remove(session);
            Log.Write(LogLevel.Error, "HudSoundsDemo", "OnPlayerReady failed for session=" + session + ": " + ex.Message);
        }
    }

    private void CleanupPlayerState(PlayerState player, bool disposeMainLayer)
    {
        if (player == null) return;
        player.Disposed = true;
        DisposeModeContent(player);
        if (player.DismissSub != null) { try { player.DismissSub.Unsubscribe(); } catch { } player.DismissSub = null; }
        if (player.EquipDismissSub != null) { try { player.EquipDismissSub.Unsubscribe(); } catch { } player.EquipDismissSub = null; }
        if (player.EquipLayer != null) { try { player.EquipLayer.Dispose(); } catch { } player.EquipLayer = null; }
        if (disposeMainLayer && player.Layer != null) { try { player.Layer.Dispose(); } catch { } player.Layer = null; }
    }

    private void OnUserRemoved(UserData data)
    {
        readySessions.Remove(data.User);
        sessionVotes.Remove(data.User);
        RefreshBroadcastSummary();

        PlayerState player;
        if (!players.TryGetValue(data.User, out player)) return;
        players.Remove(data.User);
        CleanupPlayerState(player, disposeMainLayer: false);
        Log.Write(LogLevel.Info, "HudSoundsDemo", "PLAYER_LEFT session=" + data.User);
    }

    private void DisposeModeContent(PlayerState player)
    {
        foreach (IEventSubscription sub in player.Subs)
        {
            if (sub != null) { try { sub.Unsubscribe(); } catch { } }
        }
        player.Subs.Clear();

        if (player.Inventory != null)
        {
            try { player.Inventory.Dispose(); } catch { }
            player.Inventory = null;
        }
        RemoveIfAlive(player.EquipPanel); player.EquipPanel = null;
        player.EquipStatus = null;
        player.EquipSlots.Clear();

        RemoveIfAlive(player.SheetPanel); player.SheetPanel = null;
        player.SheetThemeBadge = null;
        player.SoundReadout = null;
        player.SheetTargetButtons.Clear();
        player.SheetSlider = null;
        player.SheetSliderEcho = null;
        player.SheetScroll = null;
        player.SheetStatus = null;

        RemoveIfAlive(player.SegPanel); player.SegPanel = null; player.SegStack = null;
        RemoveIfAlive(player.PaletteStack); player.PaletteStack = null;
        RemoveIfAlive(player.MenuHeader); player.MenuHeader = null;
        RemoveIfAlive(player.MenuStack); player.MenuStack = null;
        RemoveIfAlive(player.ActionStack); player.ActionStack = null;
        RemoveIfAlive(player.SliderPanel); player.SliderPanel = null;
        player.MusicSlider = null; player.SilentSlider = null;
        player.SliderEcho = null; player.ControlsStatus = null;
    }

    private static void RemoveIfAlive(HudText el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudPanel el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudStack el) { if (el != null) { try { el.Remove(); } catch { } } }

    private static HudTheme ResolveTheme(string name, out string canonical)
    {
        string key = (name ?? "").Trim().ToLowerInvariant();
        if (key == "fantasy") { canonical = "Fantasy"; return HudTheme.Fantasy; }
        if (key == "racing") { canonical = "Racing"; return HudTheme.Racing; }
        if (key == "cozy") { canonical = "Cozy"; return HudTheme.Cozy; }
        canonical = "Native";
        return HudTheme.Native;
    }

    private void ApplyPlayerTheme(PlayerState player, string name)
    {
        string canonical;
        HudTheme theme = ResolveTheme(name, out canonical);
        player.ThemeName = canonical;
        if (player.Layer != null) player.Layer.SetTheme(theme);
        if (player.EquipLayer != null) player.EquipLayer.SetTheme(theme);
        if (player.SheetThemeBadge != null) player.SheetThemeBadge.Text = "Theme: " + canonical;
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "THEME_SET session=" + player.Session + " scope=private theme=" + canonical);
    }

    private void RebuildPlayerMode(PlayerState player)
    {
        if (player == null || player.Disposed || player.Layer == null) return;
        DisposeModeContent(player);
        string canonical;
        HudTheme theme = ResolveTheme(player.ThemeName, out canonical);
        player.ThemeName = canonical;
        player.Layer.SetTheme(theme);
        if (player.EquipLayer != null) player.EquipLayer.SetTheme(theme);

        if (player.Mode == ModeControls)
        {
            BuildControlsConcept09Mode(player);
        }
        else if (player.Mode == ModeInventory)
        {
            BuildInventoryConcept10Mode(player);
        }
        else
        {
            BuildStateSheetConcept05Mode(player);
        }
    }

    // ---- Mode 1: Concept 05 (Four-Theme State Sheet & Curated Sound Selector) ----
    private void BuildStateSheetConcept05Mode(PlayerState player)
    {
        HudLayer layer = player.Layer;
        SessionId session = player.Session;

        player.SheetPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 68,
            Width = 1020,
            Height = 590,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SheetPanel.ChildOrder = 1;
        player.SheetPanel.Padding = 18f;
        player.SheetPanel.InheritTheme();
        player.SheetPanel.Visible = true;

        // Title + Theme badge + Theme quick-switch buttons
        HudText title = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 460,
            Height = 28,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        title.Parent = player.SheetPanel;
        title.FontSize = 18;
        title.Weight = HudWeight.Bold;
        title.Text = "Concept 05 · State Sheet & Sound Selector";
        title.Visible = true;

        player.SheetThemeBadge = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 28,
            Width = 260,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SheetThemeBadge.Parent = player.SheetPanel;
        player.SheetThemeBadge.FontSize = 13;
        player.SheetThemeBadge.Text = "Theme: " + player.ThemeName;
        player.SheetThemeBadge.Visible = true;

        HudStack themeRow = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 0,
            Width = 432,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        themeRow.Parent = player.SheetPanel;
        themeRow.ChildOrder = 0;
        themeRow.Orientation = HudStackOrientation.Horizontal;
        themeRow.Spacing = 8f;
        themeRow.AutoSize = true;
        themeRow.Visible = true;

        for (int i = 0; i < ThemeNames.Length; ++i)
        {
            string tName = ThemeNames[i];
            HudButton tBtn = layer.CreateButton(new HudLayout
            {
                Width = 98,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            tBtn.Parent = themeRow;
            tBtn.ChildOrder = i;
            tBtn.Text = tName;
            tBtn.Style = HudButtonStyle.Secondary;
            tBtn.AutoSize = true;
            tBtn.MinWidth = 98f;
            tBtn.SetSounds(HudSound.Hover, HudSound.ClickSmall);
            tBtn.Visible = true;
            player.Subs.Add(tBtn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ApplyPlayerTheme(player, tName);
                ++clickSeq;
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Theme:" + tName + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // Section A: Target Button Row (Normal/Hover/Pressed/Focus/Disabled states under active theme)
        HudText targetHeader = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 62,
            Width = 940,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        targetHeader.Parent = player.SheetPanel;
        targetHeader.FontSize = 13;
        targetHeader.Weight = HudWeight.Bold;
        targetHeader.Text = "TARGET CONTROLS (Primary / Secondary / Quiet / Caution / Disabled + Slider + Scroll)";
        targetHeader.Visible = true;

        HudStack targetRow = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 88,
            Width = 980,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        targetRow.Parent = player.SheetPanel;
        targetRow.ChildOrder = 1;
        targetRow.Orientation = HudStackOrientation.Horizontal;
        targetRow.Spacing = 12f;
        targetRow.AutoSize = true;
        targetRow.Visible = true;

        string[] targetLabels = new[] { "Target Primary", "Target Secondary", "Target Quiet", "Target Caution", "Target Disabled" };
        HudButtonStyle[] targetStyles = new[]
        {
            HudButtonStyle.Primary, HudButtonStyle.Secondary, HudButtonStyle.Quiet, HudButtonStyle.Caution, HudButtonStyle.Secondary
        };
        HudShortcut[] targetShortcuts = new[]
        {
            HudShortcut.Action1, HudShortcut.Action2, HudShortcut.None, HudShortcut.None, HudShortcut.None
        };
        float[] targetWidths = new[] { 176f, 186f, 152f, 168f, 174f };

        for (int i = 0; i < targetLabels.Length; ++i)
        {
            string label = targetLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = targetWidths[i],
                Height = 46,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = targetRow;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Style = targetStyles[i];
            btn.Shortcut = targetShortcuts[i];
            btn.AutoSize = true;
            btn.MinWidth = targetWidths[i];
            btn.Enabled = (i != 4);
            btn.SetSounds(player.ButtonHover, player.ButtonActivate);
            btn.Visible = true;
            player.SheetTargetButtons.Add(btn);

            if (i != 4)
            {
                player.Subs.Add(btn.SubscribeToClick(data =>
                {
                    if (data.SessionId != session || player.Disposed) return;
                    ++clickSeq;
                    SetSheetStatus(player, "Activated " + label + " (" + data.Source + ") sounds=" + btn.HoverSound + "/" + btn.ActivateSound);
                    Log.Write(LogLevel.Info, "HudSoundsDemo",
                        "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                        " scope=private target=" + label + " hoverSound=" + btn.HoverSound +
                        " activateSound=" + btn.ActivateSound + " source=" + data.Source + " seq=" + data.Sequence);
                }));
            }
        }

        // Section B: Target Slider (left) + Target Scroll (right)
        player.SheetSlider = layer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 160,
            Width = 450,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SheetSlider.Parent = player.SheetPanel;
        player.SheetSlider.ChildOrder = 2;
        player.SheetSlider.Axis = HudAxis.Horizontal;
        player.SheetSlider.SetRange(0f, 100f, 5f);
        player.SheetSlider.Value = player.SheetSliderValue;
        player.SheetSlider.Text = "Target Slider";
        player.SheetSlider.Tooltip = "Target Slider for testing curated hover/commit sounds";
        player.SheetSlider.Enabled = true;
        player.SheetSlider.SetSounds(player.SliderHover, player.SliderActivate);
        player.SheetSlider.Visible = true;
        player.Subs.Add(player.SheetSlider.SubscribeToValueChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++sliderSeq;
            if (data.IsFinal)
            {
                player.SheetSliderValue = data.Value;
                if (player.SheetSliderEcho != null)
                {
                    player.SheetSliderEcho.Text = "Committed: " + (int)Math.Round(data.Value) + "% (" + data.Source + ")";
                }
                SetSheetStatus(player, "Slider Commit " + (int)Math.Round(data.Value) + "% (" + data.Source + ")");
            }
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "SLIDER_VALUE#" + sliderSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=TargetSlider isFinal=" + data.IsFinal + " value=" + data.Value +
                " gesture=" + data.GestureId + " rev=" + data.InputRevision +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        player.SheetSliderEcho = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 228,
            Width = 450,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SheetSliderEcho.Parent = player.SheetPanel;
        player.SheetSliderEcho.FontSize = 13;
        player.SheetSliderEcho.Text = "Committed: " + (int)Math.Round(player.SheetSliderValue) + "%";
        player.SheetSliderEcho.Visible = true;

        HudProgress themeProg = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 254,
            Width = 450,
            Height = 12,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        themeProg.Parent = player.SheetPanel;
        themeProg.Value = 0.65f;
        themeProg.Visible = true;

        // Target Scroll container (right side) with 8 text rows so scrollbar has generous page track
        player.SheetScroll = layer.CreateScroll(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 160,
            Width = 480,
            Height = 114,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SheetScroll.Parent = player.SheetPanel;
        player.SheetScroll.ChildOrder = 3;
        player.SheetScroll.Axis = HudAxis.Vertical;
        player.SheetScroll.Padding = 8f;
        player.SheetScroll.SetSounds(player.ScrollHover, player.ScrollActivate);
        player.SheetScroll.Visible = true;

        HudStack scrollContent = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            Width = 436,
            Height = 360,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        scrollContent.Parent = player.SheetScroll;
        scrollContent.Orientation = HudStackOrientation.Vertical;
        scrollContent.Spacing = 6f;
        scrollContent.AutoSize = true;
        scrollContent.Visible = true;

        for (int i = 0; i < 6; ++i)
        {
            HudText rowTxt = layer.CreateText(new HudLayout
            {
                Width = 420,
                Height = 46,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            rowTxt.Parent = scrollContent;
            rowTxt.ChildOrder = i;
            rowTxt.FontSize = 14;
            rowTxt.Text = "Target Scroll Item " + (i + 1) + " — page track plays activate sound; drag/wheel silent";
            rowTxt.Visible = true;
        }

        // Section C: Current sound selection readout + Hover / Activate selector buttons
        player.SoundReadout = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 284,
            Width = 940,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SoundReadout.Parent = player.SheetPanel;
        player.SoundReadout.FontSize = 14;
        player.SoundReadout.Weight = HudWeight.Bold;
        player.SoundReadout.Visible = true;
        UpdateSoundReadout(player);

        HudText hoverLabel = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 314,
            Width = 940,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        hoverLabel.Parent = player.SheetPanel;
        hoverLabel.FontSize = 12;
        hoverLabel.Weight = HudWeight.Bold;
        hoverLabel.Text = "SET HOVER SOUND (applies SetSounds to Target Buttons, Slider & Scroll):";
        hoverLabel.Visible = true;

        HudStack hoverRow = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 338,
            Width = 980,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        hoverRow.Parent = player.SheetPanel;
        hoverRow.ChildOrder = 4;
        hoverRow.Orientation = HudStackOrientation.Horizontal;
        hoverRow.Spacing = 8f;
        hoverRow.AutoSize = true;
        hoverRow.Visible = true;

        for (int i = 0; i < AllSounds.Length; ++i)
        {
            HudSound choice = AllSounds[i];
            string label = "H:" + SoundShortLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 122,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = hoverRow;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Style = HudButtonStyle.Secondary;
            btn.AutoSize = true;
            btn.MinWidth = 122f;
            btn.SetSounds(HudSound.Silent, HudSound.ClickSmall);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ApplyTargetSounds(player, "all", choice, null);
                ++clickSeq;
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Selector:" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        HudText actLabel = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 412,
            Width = 940,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        actLabel.Parent = player.SheetPanel;
        actLabel.FontSize = 12;
        actLabel.Weight = HudWeight.Bold;
        actLabel.Text = "SET ACTIVATE SOUND (applies SetSounds to Target Buttons, Slider & Scroll):";
        actLabel.Visible = true;

        HudStack actRow = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 436,
            Width = 940,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        actRow.Parent = player.SheetPanel;
        actRow.ChildOrder = 5;
        actRow.Orientation = HudStackOrientation.Horizontal;
        actRow.Spacing = 8f;
        actRow.AutoSize = true;
        actRow.Visible = true;

        for (int i = 0; i < AllSounds.Length; ++i)
        {
            HudSound choice = AllSounds[i];
            string label = "A:" + SoundShortLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 122,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = actRow;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Style = HudButtonStyle.Secondary;
            btn.AutoSize = true;
            btn.MinWidth = 122f;
            btn.SetSounds(HudSound.Silent, HudSound.ClickSmall);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ApplyTargetSounds(player, "all", null, choice);
                ++clickSeq;
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Selector:" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        player.SheetStatus = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 940,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SheetStatus.Parent = player.SheetPanel;
        player.SheetStatus.FontSize = 13;
        player.SheetStatus.Text = "Ready · Chat: /theme native|fantasy|racing|cozy, /mode sheet|controls|inventory, /sound <hover> <activate>, /reset";
        player.SheetStatus.Visible = true;
    }

    private void ApplyTargetSounds(PlayerState player, string scope, HudSound? hoverOpt, HudSound? activateOpt)
    {
        if (player == null || player.Disposed) return;
        string s = (scope ?? "all").Trim().ToLowerInvariant();
        if (s == "all" || s == "button" || s == "buttons")
        {
            if (hoverOpt.HasValue) player.ButtonHover = hoverOpt.Value;
            if (activateOpt.HasValue) player.ButtonActivate = activateOpt.Value;
            foreach (HudButton b in player.SheetTargetButtons)
            {
                if (b != null) b.SetSounds(player.ButtonHover, player.ButtonActivate);
            }
        }
        if (s == "all" || s == "slider")
        {
            if (hoverOpt.HasValue) player.SliderHover = hoverOpt.Value;
            if (activateOpt.HasValue) player.SliderActivate = activateOpt.Value;
            if (player.SheetSlider != null) player.SheetSlider.SetSounds(player.SliderHover, player.SliderActivate);
            if (player.MusicSlider != null) player.MusicSlider.SetSounds(player.SliderHover, player.SliderActivate);
        }
        if (s == "all" || s == "scroll")
        {
            if (hoverOpt.HasValue) player.ScrollHover = hoverOpt.Value;
            if (activateOpt.HasValue) player.ScrollActivate = activateOpt.Value;
            if (player.SheetScroll != null) player.SheetScroll.SetSounds(player.ScrollHover, player.ScrollActivate);
            if (player.Inventory != null && player.Inventory.Scroll != null)
            {
                player.Inventory.Scroll.SetSounds(player.ScrollHover, player.ScrollActivate);
            }
        }
        UpdateSoundReadout(player);
        ++soundChangeSeq;
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "SOUNDS_SET#" + soundChangeSeq + " session=" + player.Session + " target=" + s +
            " btn=" + player.ButtonHover + "/" + player.ButtonActivate +
            " slider=" + player.SliderHover + "/" + player.SliderActivate +
            " scroll=" + player.ScrollHover + "/" + player.ScrollActivate);
    }

    private static void UpdateSoundReadout(PlayerState player)
    {
        if (player != null && player.SoundReadout != null)
        {
            player.SoundReadout.Text =
                "Current Sounds — Buttons: " + player.ButtonHover + "/" + player.ButtonActivate +
                "  |  Slider: " + player.SliderHover + "/" + player.SliderActivate +
                "  |  Scroll: " + player.ScrollHover + "/" + player.ScrollActivate;
        }
    }

    private static void SetSheetStatus(PlayerState player, string text)
    {
        if (player != null && player.SheetStatus != null) player.SheetStatus.Text = text;
    }

    // ---- Mode 2: Concept 09 (Segmented, Menu, Palette, Action Row, Labelled Sliders) ----
    private void BuildControlsConcept09Mode(PlayerState player)
    {
        HudLayer layer = player.Layer;
        SessionId session = player.Session;

        // 1. Segmented single-select Stack (TopRight so TopLeft Concept 01 broadcast stays clear)
        player.SegPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = -20,
            OffsetY = 64,
            Width = 408,
            Height = 84,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SegPanel.ChildOrder = 1;
        player.SegPanel.InheritTheme();
        player.SegPanel.Padding = 6f;
        player.SegPanel.Visible = true;

        player.SegStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            Width = 384,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SegStack.Parent = player.SegPanel;
        player.SegStack.Orientation = HudStackOrientation.Horizontal;
        player.SegStack.Spacing = 6f;
        player.SegStack.AutoSize = true;
        player.SegStack.SelectionMode = HudSelectionMode.Single;
        player.SegStack.Visible = true;

        HudSound[] segHover = new[] { HudSound.Hover, HudSound.Default, HudSound.Silent };
        HudSound[] segAct = new[] { HudSound.ClickSmall, HudSound.Default, HudSound.Silent };

        HudButton selSeg = null;
        for (int i = 0; i < SegLabels.Length; ++i)
        {
            int idx = i;
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 120,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.SegStack;
            btn.ChildOrder = i;
            btn.Text = SegLabels[i];
            btn.Icon = SegIcons[i];
            btn.Style = HudButtonStyle.Secondary;
            btn.SetSounds(segHover[i], segAct[i]);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                player.SegIndex = idx;
                ++clickSeq;
                SetControlsStatus(player, "Seg: " + SegLabels[idx] + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Seg:" + SegLabels[idx] + " source=" + data.Source + " seq=" + data.Sequence);
            }));
            if (i == player.SegIndex) selSeg = btn;
        }
        if (selSeg != null) player.SegStack.SelectedButton = selSeg;
        player.Subs.Add(player.SegStack.SubscribeToSelectionChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++selectSeq;
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "SELECT_CHANGED#" + selectSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private stack=SegStack elem=" + data.SelectedElementId +
                " rev=" + data.SelectionRevision + " seq=" + data.Sequence);
        }));

        // 2. Vertical icon-only palette (CenterLeft)
        player.PaletteStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 18,
            OffsetY = 30,
            Width = 54,
            Height = 224,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.PaletteStack.ChildOrder = 2;
        player.PaletteStack.Orientation = HudStackOrientation.Vertical;
        player.PaletteStack.Spacing = 8f;
        player.PaletteStack.AutoSize = true;
        player.PaletteStack.Visible = true;

        HudSound[] palHover = new[] { HudSound.Hover, HudSound.Default, HudSound.Silent, HudSound.Silent };
        HudSound[] palAct = new[] { HudSound.ClickSmall, HudSound.Default, HudSound.Confirm, HudSound.Silent };

        for (int i = 0; i < PaletteIcons.Length; ++i)
        {
            string name = PaletteNames[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 48,
                Height = 48,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.PaletteStack;
            btn.ChildOrder = i;
            btn.Icon = PaletteIcons[i];
            btn.Tooltip = name;
            btn.Style = HudButtonStyle.Secondary;
            btn.SetSounds(palHover[i], palAct[i]);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++clickSeq;
                SetControlsStatus(player, "Palette: " + name + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Palette:" + name + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 3. Vertical Game Menu (CenterRight)
        player.MenuHeader = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -20,
            OffsetY = -112,
            Width = 224,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MenuHeader.FontSize = 13;
        player.MenuHeader.Weight = HudWeight.Bold;
        player.MenuHeader.Text = "GAME MENU";
        player.MenuHeader.Visible = true;

        player.MenuStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -20,
            OffsetY = 10,
            Width = 224,
            Height = 220,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MenuStack.ChildOrder = 3;
        player.MenuStack.Orientation = HudStackOrientation.Vertical;
        player.MenuStack.Spacing = 10f;
        player.MenuStack.CrossAlignment = HudCrossAlignment.Stretch;
        player.MenuStack.AutoSize = true;
        player.MenuStack.Visible = true;

        HudSound[] menuHover = new[] { HudSound.Default, HudSound.Hover, HudSound.ClickSmall, HudSound.Silent };
        HudSound[] menuAct = new[] { HudSound.Confirm, HudSound.ClickLarge, HudSound.ClickSmall, HudSound.Confirm };

        for (int i = 0; i < MenuLabels.Length; ++i)
        {
            string label = MenuLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 224,
                Height = 46,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.MenuStack;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Icon = MenuIcons[i];
            btn.Style = i == 0 ? HudButtonStyle.Primary : (i == 3 ? HudButtonStyle.Caution : HudButtonStyle.Secondary);
            btn.SetSounds(menuHover[i], menuAct[i]);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++clickSeq;
                SetControlsStatus(player, "Menu: " + label + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Menu:" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 4. Labelled Sliders panel (BottomLeft)
        player.SliderPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 18,
            OffsetY = -88,
            Width = 392,
            Height = 226,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SliderPanel.ChildOrder = 4;
        player.SliderPanel.Padding = 16f;
        player.SliderPanel.InheritTheme();
        player.SliderPanel.Visible = true;

        HudText sliderTitle = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 360,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        sliderTitle.Parent = player.SliderPanel;
        sliderTitle.FontSize = 13;
        sliderTitle.Weight = HudWeight.Bold;
        sliderTitle.Text = "AUDIO SLIDERS (Default + Silent)";
        sliderTitle.Visible = true;

        player.MusicSlider = layer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 26,
            Width = 360,
            Height = 54,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MusicSlider.Parent = player.SliderPanel;
        player.MusicSlider.ChildOrder = 0;
        player.MusicSlider.Axis = HudAxis.Horizontal;
        player.MusicSlider.SetRange(0f, 100f, 5f);
        player.MusicSlider.Value = player.MusicVolume;
        player.MusicSlider.Text = "Music Volume";
        player.MusicSlider.Tooltip = "Default sound (Commit=ClickSmall; drag silent)";
        player.MusicSlider.Enabled = true;
        player.MusicSlider.SetSounds(player.SliderHover, player.SliderActivate);
        player.MusicSlider.Visible = true;
        player.Subs.Add(player.MusicSlider.SubscribeToValueChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++sliderSeq;
            if (data.IsFinal)
            {
                player.MusicVolume = data.Value;
                if (player.SliderEcho != null)
                {
                    player.SliderEcho.Text = "Music: " + (int)Math.Round(player.MusicVolume) + "% · Silent: " + (int)Math.Round(player.SilentPitch) + "%";
                }
                SetControlsStatus(player, "Music Volume: " + (int)Math.Round(data.Value) + "% (" + data.Source + ")");
            }
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "SLIDER_VALUE#" + sliderSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=MusicVolume isFinal=" + data.IsFinal + " value=" + data.Value +
                " gesture=" + data.GestureId + " rev=" + data.InputRevision +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        player.SilentSlider = layer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 86,
            Width = 360,
            Height = 54,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SilentSlider.Parent = player.SliderPanel;
        player.SilentSlider.ChildOrder = 1;
        player.SilentSlider.Axis = HudAxis.Horizontal;
        player.SilentSlider.SetRange(0f, 100f, 5f);
        player.SilentSlider.Value = player.SilentPitch;
        player.SilentSlider.Text = "Silent Slider";
        player.SilentSlider.Tooltip = "Explicit Silent/Silent slider";
        player.SilentSlider.Enabled = true;
        player.SilentSlider.SetSounds(HudSound.Silent, HudSound.Silent);
        player.SilentSlider.Visible = true;
        player.Subs.Add(player.SilentSlider.SubscribeToValueChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++sliderSeq;
            if (data.IsFinal)
            {
                player.SilentPitch = data.Value;
                if (player.SliderEcho != null)
                {
                    player.SliderEcho.Text = "Music: " + (int)Math.Round(player.MusicVolume) + "% · Silent: " + (int)Math.Round(player.SilentPitch) + "%";
                }
                SetControlsStatus(player, "Silent Slider: " + (int)Math.Round(data.Value) + "% (" + data.Source + ")");
            }
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "SLIDER_VALUE#" + sliderSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=SilentSlider isFinal=" + data.IsFinal + " value=" + data.Value +
                " gesture=" + data.GestureId + " rev=" + data.InputRevision +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        player.SliderEcho = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 148,
            Width = 360,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SliderEcho.Parent = player.SliderPanel;
        player.SliderEcho.FontSize = 13;
        player.SliderEcho.Text = "Music: " + (int)Math.Round(player.MusicVolume) + "% · Silent: " + (int)Math.Round(player.SilentPitch) + "%";
        player.SliderEcho.Visible = true;

        player.ControlsStatus = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 172,
            Width = 360,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ControlsStatus.Parent = player.SliderPanel;
        player.ControlsStatus.FontSize = 12;
        player.ControlsStatus.Text = "Concept 09 · varied Default/Silent/curated sounds";
        player.ControlsStatus.Visible = true;

        // 5. Horizontal Action Row (BottomCenter)
        player.ActionStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -20,
            Width = 740,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ActionStack.ChildOrder = 5;
        player.ActionStack.Orientation = HudStackOrientation.Horizontal;
        player.ActionStack.Spacing = 8f;
        player.ActionStack.AutoSize = true;
        player.ActionStack.Visible = true;

        HudSound[] actHover = new[] { HudSound.Default, HudSound.Hover, HudSound.Silent, HudSound.ClickSmall, HudSound.Hover };
        HudSound[] actAct = new[] { HudSound.Default, HudSound.ClickSmall, HudSound.Silent, HudSound.Page, HudSound.Confirm };

        for (int i = 0; i < ActionLabels.Length; ++i)
        {
            string label = ActionLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 134,
                Height = 46,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.ActionStack;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Icon = ActionIcons[i];
            btn.Shortcut = ActionShortcuts[i];
            btn.AutoSize = true;
            btn.MinWidth = 134f;
            btn.Style = i == 0 ? HudButtonStyle.Primary : HudButtonStyle.Secondary;
            btn.SetSounds(actHover[i], actAct[i]);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++clickSeq;
                SetControlsStatus(player, "Action: " + label + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Action:" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }
    }

    private static void SetControlsStatus(PlayerState player, string text)
    {
        if (player != null && player.ControlsStatus != null) player.ControlsStatus.Text = text;
    }

    // ---- Mode 3: Concept 10 (Scrolling InventoryGrid + Equipment Drop Slots) ----
    private void BuildInventoryConcept10Mode(PlayerState player)
    {
        SessionId session = player.Session;
        player.Inventory = new InventoryGrid(player.Layer, new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 16,
            OffsetY = 78,
            Width = 880,
            Height = 656,
            SafeArea = HudSafeArea.PlatformSafe,
        }, columns: 5, rows: 5);

        player.Inventory.SetScrolling(true, 40);
        if (player.Inventory.Scroll != null)
        {
            player.Inventory.Scroll.SetSounds(player.ScrollHover,
                player.ScrollActivate == HudSound.Default ? HudSound.Page : player.ScrollActivate);
        }
        player.Inventory.EnableDrag(true);

        BuildEquipPanel(player);
        foreach (var kv in player.EquipSlots)
        {
            player.Inventory.BindEquipTarget(kv.Key, kv.Value.Button);
        }

        player.Inventory.Selected += (item, data) => OnItemSelected(session, item, data);
        player.Inventory.UseRequested += (item, data) => OnItemUse(session, item, data);
        player.Inventory.DropRequested += (item, data) => OnItemDrop(session, item, data);
        player.Inventory.MoveRequested += (item, destIndex, data) => OnMoveRequested(session, item, destIndex, data);
        player.Inventory.EquipRequested += (item, slotId, data) => OnEquipRequested(session, item, slotId, data);

        SeedInventoryItems(player);
        player.Inventory.SetItems(player.Items);
        UpdateInventoryFooter(player);
        player.Inventory.Show(false);
    }

    private void BuildEquipPanel(PlayerState player)
    {
        HudLayer eqLayer = player.EquipLayer;
        player.EquipPanel = eqLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -16,
            OffsetY = 78,
            Width = 280,
            Height = 456,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.EquipPanel.ChildOrder = 10;
        player.EquipPanel.Padding = 16f;
        player.EquipPanel.InheritTheme();
        player.EquipPanel.Visible = true;

        HudText header = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 248,
            Height = 30,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        header.Parent = player.EquipPanel;
        header.Text = "Equipment (Drop Sounds)";
        header.FontSize = 18;
        header.Weight = HudWeight.Bold;
        header.Visible = true;

        CreateEquipSlot(player, "head", "Head", "Hat slot", 44, 0, HudSound.Hover, HudSound.Confirm);
        CreateEquipSlot(player, "hand", "Hand", "Weapon slot", 148, 1, HudSound.Default, HudSound.ClickLarge);
        CreateEquipSlot(player, "back", "Back", "Shield slot", 252, 2, HudSound.Silent, HudSound.Silent);

        player.EquipStatus = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 362,
            Width = 248,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.EquipStatus.Parent = player.EquipPanel;
        player.EquipStatus.FontSize = 13;
        player.EquipStatus.Text = "Drop uses target slot's activate sound";
        player.EquipStatus.Visible = true;
    }

    private void CreateEquipSlot(PlayerState player, string slotId, string title, string ruleHint, float y, int order,
        HudSound hoverSound, HudSound activateSound)
    {
        HudLayer eqLayer = player.EquipLayer;
        HudButton btn = eqLayer.CreateButton(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = y,
            Width = 76,
            Height = 76,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        btn.Parent = player.EquipPanel;
        btn.ChildOrder = order;
        btn.Variant = HudButtonVariant.Slot;
        btn.Text = title;
        btn.Tooltip = title + " (" + ruleHint + ")";
        btn.Enabled = true;
        btn.SetSounds(hoverSound, activateSound);
        btn.Visible = true;

        HudText label = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 88,
            OffsetY = y + 2,
            Width = 160,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        label.Parent = player.EquipPanel;
        label.Text = title + " · " + activateSound;
        label.FontSize = 13;
        label.Weight = HudWeight.Bold;
        label.Visible = true;

        HudText ruleLabel = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 88,
            OffsetY = y + 23,
            Width = 160,
            Height = 18,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        ruleLabel.Parent = player.EquipPanel;
        ruleLabel.Text = ruleHint;
        ruleLabel.FontSize = 12;
        ruleLabel.Visible = true;

        HudText itemName = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 88,
            OffsetY = y + 44,
            Width = 160,
            Height = 30,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        itemName.Parent = player.EquipPanel;
        itemName.Text = "Empty";
        itemName.FontSize = 14;
        itemName.Visible = true;

        player.EquipSlots[slotId] = new EquipSlotUi
        {
            SlotId = slotId,
            Title = title,
            RuleHint = ruleHint,
            Button = btn,
            ItemName = itemName,
            Equipped = null,
            HoverSound = hoverSound,
            ActivateSound = activateSound,
        };
    }

    private void SeedInventoryItems(PlayerState player)
    {
        player.Items.Clear();
        player.ItemTags.Clear();
        foreach (var kv in player.EquipSlots)
        {
            kv.Value.Equipped = null;
            ApplyEquipSlotVisual(kv.Value);
        }
        if (player.EquipStatus != null) player.EquipStatus.Text = "Drop uses target slot's activate sound";
        player.Coins = 112;
        player.Gems = 3;

        Color common = new Color(0.55f, 0.60f, 0.65f, 1.0f);
        Color uncommon = new Color(0.42f, 0.80f, 0.36f, 1.0f);
        Color rare = new Color(0.32f, 0.64f, 1.0f, 1.0f);
        Color epic = new Color(0.72f, 0.48f, 1.0f, 1.0f);
        Color legendary = new Color(1.0f, 0.77f, 0.22f, 1.0f);

        Action<string, string, string, int, Color, string, int, string, string> add =
            (id, name, icon, count, rarity, desc, pips, category, tag) =>
            {
                player.Items.Add(new InventoryItem(id, name, icon, count, rarity, desc, pips, category));
                player.ItemTags[id] = tag;
            };

        add("item-01", "Explorer Hat", "eye", 1, rare, "Wide-brim hat for Head slot.", 3, "Gear", "Hat");
        add("item-02", "Starforged Blade", "target", 1, epic, "Balanced blade for Hand slot.", 3, "Gear", "Weapon");
        add("item-03", "Aegis Shield", "box", 1, rare, "Reinforced buckler for Back slot.", 3, "Gear", "Shield");
        add("item-04", "Healing Tonic", "brush", 6, uncommon, "Restores health.", 2, "Supplies", "Consumable");
        add("item-05", "Wisp Lantern", "play", 1, rare, "Reveals hidden paths.", 3, "Gear", "Tool");
        add("item-06", "Ranger Cloak", "leave", 1, uncommon, "Weatherproof cloak for Back slot.", 2, "Gear", "Cloak");
        add("item-07", "Sunlit Crown", "photo", 1, legendary, "Ceremonial circlet for Head slot.", 4, "Gear", "Hat");
        add("item-08", "Field Compass", "settings", 1, uncommon, "Points toward waypoint.", 2, "Quest", "Tool");
        add("item-09", "Ember Prism", "shop", 5, rare, "Warm glowing crystal.", 2, "Supplies", "Material");
        add("item-10", "Iron Pick", "hand", 1, common, "Mining pick for Hand slot.", 1, "Gear", "Tool");
        string[] extraIcons = new[] { "box", "grid", "rotate", "eye", "brush", "target", "play", "settings", "shop", "hand", "photo", "leave" };
        for (int i = 11; i <= 32; ++i)
        {
            string id = string.Format("item-{0:00}", i);
            string tag = (i % 4 == 0) ? "Hat" : (i % 4 == 1 ? "Weapon" : (i % 4 == 2 ? "Shield" : "Consumable"));
            string cat = (tag == "Consumable") ? "Supplies" : "Gear";
            add(id, "Pack Item " + i, extraIcons[i % extraIcons.Length], (i % 5) + 1,
                (i % 3 == 0) ? rare : uncommon, "Scrollable backpack item #" + i + ".", (i % 3) + 1, cat, tag);
        }
    }

    private static void ApplyEquipSlotVisual(EquipSlotUi slot)
    {
        if (slot == null || slot.Button == null) return;
        if (slot.Equipped != null)
        {
            slot.Button.Text = slot.Equipped.Name;
            slot.Button.Icon = slot.Equipped.Icon ?? "";
            slot.Button.RarityPips = slot.Equipped.RarityPips;
            if (slot.ItemName != null) slot.ItemName.Text = slot.Equipped.Name;
        }
        else
        {
            slot.Button.Text = slot.Title;
            slot.Button.Icon = "";
            slot.Button.RarityPips = 0;
            if (slot.ItemName != null) slot.ItemName.Text = "Empty";
        }
    }

    private static void UpdateInventoryFooter(PlayerState player)
    {
        if (player == null || player.Inventory == null) return;
        float weight = player.Items.Count * 1.1f;
        player.Inventory.SetFooter(player.Coins + " coins · " + player.Gems + " gems", weight, 50f);
    }

    private void OnItemSelected(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || item == null) return;
        ++clickSeq;
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "INV_SELECT#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " item=" + item.Id + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemUse(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || item == null) return;
        ++clickSeq;
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "INV_USE#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " item=" + item.Id + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemDrop(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || item == null) return;
        ++clickSeq;
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "INV_DROP#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " item=" + item.Id + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnMoveRequested(SessionId session, InventoryItem item, int destIndex, HudDragData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || item == null || player.Inventory == null) return;
        int srcIndex = -1;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            if (player.Items[i].Id == item.Id) { srcIndex = i; break; }
        }
        ++moveSeq;
        if (srcIndex < 0)
        {
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False item=" + item.Id + " dest=" + destIndex + " source=" + data.Source + " seq=" + data.Sequence);
            return;
        }
        if (destIndex >= 0 && destIndex < player.Items.Count && destIndex != srcIndex)
        {
            InventoryItem tmp = player.Items[destIndex];
            player.Items[destIndex] = player.Items[srcIndex];
            player.Items[srcIndex] = tmp;
            player.Inventory.SetItems(player.Items);
        }
        else if (destIndex >= player.Items.Count && srcIndex != player.Items.Count - 1)
        {
            InventoryItem moved = player.Items[srcIndex];
            player.Items.RemoveAt(srcIndex);
            player.Items.Add(moved);
            player.Inventory.SetItems(player.Items);
        }
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " accepted=True item=" + item.Id + " from=" + srcIndex + " dest=" + destIndex +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnEquipRequested(SessionId session, InventoryItem item, string slotId, HudDragData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || item == null) return;
        EquipSlotUi slot;
        if (!player.EquipSlots.TryGetValue(slotId ?? "", out slot)) return;
        string tag;
        player.ItemTags.TryGetValue(item.Id, out tag);
        bool matches =
            (slotId == "head" && tag == "Hat") ||
            (slotId == "hand" && (tag == "Weapon" || tag == "Tool")) ||
            (slotId == "back" && (tag == "Shield" || tag == "Cloak"));
        ++equipSeq;
        if (matches)
        {
            slot.Equipped = item;
            ApplyEquipSlotVisual(slot);
            if (player.EquipStatus != null)
            {
                player.EquipStatus.Text = "Equipped " + item.Name + " in " + slot.Title + " (" + slot.ActivateSound + ")";
            }
        }
        else if (player.EquipStatus != null)
        {
            player.EquipStatus.Text = "Rejected " + item.Name + " for " + slot.Title;
        }
        Log.Write(LogLevel.Info, "HudSoundsDemo",
            "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " accepted=" + matches + " item=" + item.Id + " slot=" + slotId +
            " slotActivateSound=" + slot.ActivateSound + " source=" + data.Source + " seq=" + data.Sequence);
    }

    // ---- Chat Commands ----
    private static bool TryParseSound(string token, out HudSound sound)
    {
        string key = (token ?? "").Trim().ToLowerInvariant().Replace("_", "").Replace("-", "");
        if (key == "default") { sound = HudSound.Default; return true; }
        if (key == "silent" || key == "none") { sound = HudSound.Silent; return true; }
        if (key == "clicksmall" || key == "small") { sound = HudSound.ClickSmall; return true; }
        if (key == "clicklarge" || key == "large") { sound = HudSound.ClickLarge; return true; }
        if (key == "hover") { sound = HudSound.Hover; return true; }
        if (key == "confirm") { sound = HudSound.Confirm; return true; }
        if (key == "page") { sound = HudSound.Page; return true; }
        sound = HudSound.Default;
        return false;
    }

    private void OnChatMessage(ChatData data)
    {
        if (data == null || string.IsNullOrWhiteSpace(data.Message)) return;
        string msg = data.Message.Trim();
        if (!msg.StartsWith("/", StringComparison.Ordinal)) return;

        string[] parts = msg.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;
        string cmd = parts[0].ToLowerInvariant();

        if (cmd == "/vote-reset")
        {
            voteCounts[0] = 3; voteCounts[1] = 4; voteCounts[2] = 1;
            sessionVotes.Clear();
            readySessions.Clear();
            for (int i = 0; i < voteButtons.Length; ++i)
            {
                if (voteButtons[i] != null) voteButtons[i].Badge = voteCounts[i].ToString();
            }
            if (voteStack != null && voteButtons[1] != null) voteStack.SelectedButton = voteButtons[1];
            RefreshBroadcastSummary();
            Log.Write(LogLevel.Info, "HudSoundsDemo", "VOTE_RESET session=" + data.SourceId + " scope=broadcast");
            return;
        }

        PlayerState player;
        if (!players.TryGetValue(data.SourceId, out player) || player.Disposed) return;

        if (cmd == "/theme" && parts.Length >= 2)
        {
            ApplyPlayerTheme(player, parts[1]);
        }
        else if (cmd == "/mode" && parts.Length >= 2)
        {
            string m = parts[1].ToLowerInvariant();
            if (m == ModeSheet || m == ModeControls || m == ModeInventory)
            {
                player.Mode = m;
                RebuildPlayerMode(player);
                Log.Write(LogLevel.Info, "HudSoundsDemo",
                    "MODE_SET session=" + player.Session + " scope=private mode=" + m);
            }
        }
        else if (cmd == "/sound")
        {
            if (parts.Length == 3)
            {
                HudSound h, a;
                if (TryParseSound(parts[1], out h) && TryParseSound(parts[2], out a))
                {
                    ApplyTargetSounds(player, "all", h, a);
                }
            }
            else if (parts.Length >= 4)
            {
                string target = parts[1].ToLowerInvariant();
                HudSound h, a;
                if ((target == "all" || target == "button" || target == "buttons" || target == "slider" || target == "scroll") &&
                    TryParseSound(parts[2], out h) && TryParseSound(parts[3], out a))
                {
                    ApplyTargetSounds(player, target, h, a);
                }
            }
        }
        else if (cmd == "/reset")
        {
            player.ThemeName = "Native";
            player.ButtonHover = HudSound.Default;
            player.ButtonActivate = HudSound.Default;
            player.SliderHover = HudSound.Default;
            player.SliderActivate = HudSound.Default;
            player.ScrollHover = HudSound.Default;
            player.ScrollActivate = HudSound.Default;
            player.SheetSliderValue = 50f;
            player.MusicVolume = 50f;
            player.SilentPitch = 50f;
            player.SegIndex = 1;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudSoundsDemo",
                "RESET session=" + player.Session + " scope=private mode=" + player.Mode + " theme=" + player.ThemeName);
        }
    }
}
