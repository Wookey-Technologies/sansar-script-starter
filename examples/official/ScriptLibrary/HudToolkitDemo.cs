/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>Complete M2a + M1b toolkit demo reproducing Concept 09 (icons, key hints, badges, tooltips,
/// segmented single-select Stack, vertical icon palette, 5-button horizontal action bar, equal-width GAME MENU,
/// passive Image/Text/Progress) plus Concept 07's head-space Round Complete Panel and Concept 06 coexistence checks.</summary>
/// <remarks>Uses only the public Sansar.Simulation HUD API and ScriptLibrary.Hud kits. Subscribes to Click
/// (logging Source, Shortcut, and Sequence), SelectionChanged, Dismissed, and Trigger/Action1 world commands.</remarks>
public class HudToolkitDemo : SceneObjectScript
{
    private static readonly string[] ModeNames = new[] { "Play", "Build", "Photo" };
    private static readonly string[] PaletteIcons = new[] { "grid", "target", "eye", "settings" };
    private static readonly string[] PaletteTooltips = new[]
    {
        "Toggle snap grid",
        "Snap target mode",
        "Toggle preview visibility",
        "Palette preferences"
    };
    private static readonly string[] ActionNames = new[] { "Place", "Paint", "Move", "Rotate", "Remove" };
    private static readonly string[] ActionIcons = new[] { "box", "brush", "hand", "rotate", "remove" };
    private static readonly HudShortcut[] ActionShortcuts = new[]
    {
        HudShortcut.Action1, HudShortcut.Action2, HudShortcut.Action3, HudShortcut.Action4, HudShortcut.Action5
    };
    private static readonly string[] ActionTooltips = new[]
    {
        "Place selected prop",
        "Paint surface material",
        "Move selected object",
        "Rotate selected object",
        "Remove selected object (disabled)"
    };

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal HudLayer Layer;
        internal IEventSubscription DismissSub;
        internal IEventSubscription SelectionSub;
        internal IEventSubscription TriggerCmdSub;
        internal IEventSubscription Action1CmdSub;

        // Concept 09: TopCenter segmented single-select Stack inside pill Panel
        internal HudPanel ModePanel;
        internal HudStack ModeStack;
        internal HudButton[] ModeButtons = new HudButton[3];

        // Concept 09: CenterLeft vertical icon-only palette
        internal HudStack PaletteStack;
        internal HudButton[] PaletteButtons = new HudButton[4];

        // Concept 09: BottomCenter 5-button action bar
        internal HudStack ActionStack;
        internal HudButton[] ActionButtons = new HudButton[5];

        // Concept 09: CenterRight equal-width GAME MENU (kit)
        internal HudText MenuHeading;
        internal ButtonMenu SideMenu;
        internal HudButton[] MenuButtons = new HudButton[4];

        // Concept 07: Round Complete Panel (toggled via Shop button or /panel chat command)
        internal HudPanel RoundPanel;
        internal HudText RoundSubtitle;
        internal HudProgress RoundProgress;
        internal HudButton ReadyButton;
        internal HudButton TeamButton;
        internal HudButton LeaveButton;
        internal bool RoundPanelVisible;
        internal bool IsReady;
        internal int TeamIndex; // 0 = Coral, 1 = Teal

        // Overflow diagnostic probe (toggled via Game settings button)
        internal HudText OverflowProbe;
        internal bool OverflowVisible;

        internal int ModeIndex = 1; // "Build" selected initially like Concept 09
        internal int PaletteIndex = 0; // "grid" selected initially like Concept 09
        internal int PlaceCount = 3;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private ForEveryPlayer perPlayer;
    private HudLayer passiveLayer;
    private HudText passiveTitle;
    private HudProgress passiveProgress;
    private int clickCounter;
    private int selectionCounter;
    private int dismissCounter;
    private int worldCmdCounter;
    private int sharedModeIndex = 1; // Shared across late joiners ("Build" initially)
    private int coralScore = 12;
    private int tealScore = 9;

    /// <summary>Initializes the broadcast passive HUD, chat toggles, and per-player private toolkit HUD.</summary>
    public override void Init()
    {
        ScenePrivate.Hud.SetTheme(HudTheme.Racing);
        BuildBroadcastPassiveHud();
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        perPlayer = new ForEveryPlayer(ScenePrivate, "toolkit-controls", BuildPlayerControls);
        Log.Write(LogLevel.Info, "HudToolkitDemo", "Initialized M2a+M1b toolkit HUD demo");
    }

    private void BuildBroadcastPassiveHud()
    {
        passiveLayer = ScenePrivate.Hud.CreateLayer("toolkit-passive");

        // Passive top-left emblem + status + progress bar (Concept 06 passive click-through + Concept 09 passive Image)
        HudImage emblem = passiveLayer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 20,
            Width = 32,
            Height = 32,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        emblem.Icon = "eye";
        emblem.Visible = true;

        passiveTitle = CreateText(passiveLayer, "Toolkit Status - Build",
            HudAnchor.TopLeft, HudAnchor.TopLeft, 64, 18, 240, 22, 15, HudWeight.Bold, HudAlignment.Left,
            Color.White, HudSafeArea.PlatformSafe);
        passiveTitle.Visible = true;

        passiveProgress = passiveLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 64,
            OffsetY = 44,
            Width = 180,
            Height = 8,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        passiveProgress.FillColor = new Color(0.106f, 0.741f, 0.816f, 1.0f);
        passiveProgress.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        passiveProgress.Value = 0.65f;
        passiveProgress.Visible = true;
    }

    private void BuildPlayerControls(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var player = new PlayerState { Session = session, Layer = layer, ModeIndex = sharedModeIndex };

        // 1. Concept 09 TopCenter segmented single-select Stack nested inside a pill Panel
        player.ModePanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 64,
            Width = 372,
            Height = 80,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ModePanel.Padding = 6f;
        player.ModePanel.CornerRadius = 40f;
        player.ModePanel.Background = new Color(0.11f, 0.14f, 0.17f, 0.85f);
        player.ModePanel.BorderColor = new Color(1f, 1f, 1f, 0.35f);
        player.ModePanel.BorderWidth = 1f;
        player.ModePanel.Visible = true;

        player.ModeStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 340,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ModeStack.Parent = player.ModePanel;
        player.ModeStack.Orientation = HudStackOrientation.Horizontal;
        player.ModeStack.Spacing = 6f;
        player.ModeStack.AutoSize = true;
        player.ModeStack.SelectionMode = HudSelectionMode.Single;
        player.ModeStack.Visible = true;

        string[] modeIcons = new[] { "play", "box", "photo" };
        for (int i = 0; i < 3; ++i)
        {
            int idx = i;
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 108,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.ModeStack;
            btn.ChildOrder = i;
            btn.Text = ModeNames[i];
            btn.Icon = modeIcons[i];
            btn.Style = HudButtonStyle.Secondary;
            btn.Tooltip = i == 2 ? "Photo mode (script-overridden to Build)" : ("Switch to " + ModeNames[i] + " mode");
            btn.SubscribeToClick(data => OnModeClick(session, idx, data));
            btn.Visible = true;
            player.ModeButtons[i] = btn;
        }
        player.ModeStack.SelectedButton = player.ModeButtons[player.ModeIndex];
        player.SelectionSub = player.ModeStack.SubscribeToSelectionChanged(data => OnModeSelectionChanged(session, data));

        // 2. Concept 09 CenterLeft vertical icon-only palette inside the rail inset
        player.PaletteStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 24,
            OffsetY = 0,
            Width = 52,
            Height = 230,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.PaletteStack.Orientation = HudStackOrientation.Vertical;
        player.PaletteStack.Spacing = 10f;
        player.PaletteStack.AutoSize = true;
        player.PaletteStack.Visible = true;

        for (int i = 0; i < 4; ++i)
        {
            int idx = i;
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 48,
                Height = 48,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.PaletteStack;
            btn.ChildOrder = i;
            btn.Text = "";
            btn.Icon = PaletteIcons[i];
            btn.Style = HudButtonStyle.Secondary;
            btn.Tooltip = PaletteTooltips[i];
            btn.Selected = (i == player.PaletteIndex);
            btn.SubscribeToClick(data => OnPaletteClick(session, idx, data));
            btn.Visible = true;
            player.PaletteButtons[i] = btn;
        }

        // 3. Concept 09 BottomCenter 5-button horizontal action bar with icons, 1..5 hints, badge, disabled Remove
        player.ActionStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -24,
            Width = 640,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ActionStack.Orientation = HudStackOrientation.Horizontal;
        player.ActionStack.Spacing = 8f;
        player.ActionStack.AutoSize = true;
        player.ActionStack.Visible = true;

        for (int i = 0; i < 5; ++i)
        {
            int idx = i;
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 108,
                Height = 48,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.ActionStack;
            btn.ChildOrder = i;
            btn.Text = ActionNames[i];
            btn.Icon = ActionIcons[i];
            btn.Shortcut = ActionShortcuts[i];
            btn.Tooltip = ActionTooltips[i];
            btn.AutoSize = true;
            btn.MinWidth = 108f;
            btn.Style = (i == 0) ? HudButtonStyle.Primary : HudButtonStyle.Secondary;
            if (i == 0) btn.Badge = player.PlaceCount.ToString();
            if (i == 4) btn.Enabled = false;
            btn.SubscribeToClick(data => OnActionClick(session, idx, data));
            btn.Visible = true;
            player.ActionButtons[i] = btn;
        }

        // 4. Concept 09 CenterRight equal-width GAME MENU via ButtonMenu kit
        player.MenuHeading = CreateText(layer, "GAME MENU",
            HudAnchor.CenterRight, HudAnchor.CenterRight, -24, -172, 192, 22, 13, HudWeight.Bold, HudAlignment.Left,
            new Color(0.92f, 0.95f, 0.97f, 0.92f), HudSafeArea.PlatformSafe);
        player.MenuHeading.Visible = true;

        player.SideMenu = new ButtonMenu(layer, new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -24,
            OffsetY = 0,
            Width = 192,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        }, 10f);
        player.MenuButtons[0] = player.SideMenu.Add("Resume", data => OnMenuClick(session, 0, data), HudButtonStyle.Primary);
        player.MenuButtons[0].Icon = "play";
        player.MenuButtons[0].Shortcut = HudShortcut.Interact;
        player.MenuButtons[0].Tooltip = "Return to live scene (E)";

        player.MenuButtons[1] = player.SideMenu.Add("Shop", data => OnMenuClick(session, 1, data), HudButtonStyle.Secondary);
        player.MenuButtons[1].Icon = "shop";
        player.MenuButtons[1].Badge = "2";
        player.MenuButtons[1].Selected = true;
        player.MenuButtons[1].Tooltip = "Toggle Round Complete panel";

        player.MenuButtons[2] = player.SideMenu.Add("Game settings", data => OnMenuClick(session, 2, data), HudButtonStyle.Secondary);
        player.MenuButtons[2].Icon = "settings";
        player.MenuButtons[2].Tooltip = "Toggle overflow diagnostic test";

        player.MenuButtons[3] = player.SideMenu.Add("Leave game", data => OnMenuClick(session, 3, data), HudButtonStyle.Caution);
        player.MenuButtons[3].Icon = "leave";
        player.MenuButtons[3].Tooltip = "Leave game controls";

        // 5. Concept 07 Round Complete Panel (hidden until Shop or /panel opens it)
        BuildRoundPanel(player, layer, session);

        // 6. Intentional overflow diagnostic element (hidden until Game settings toggles it)
        player.OverflowProbe = CreateText(layer, "Overflow notice",
            HudAnchor.TopLeft, HudAnchor.TopLeft, -120, 8, 200, 24, 14, HudWeight.Bold, HudAlignment.Left,
            new Color(1f, 0.85f, 0.35f, 1f), HudSafeArea.PlatformSafe);
        player.OverflowProbe.Visible = false;

        // Subscribe to Layer Dismissed + world commands (proves empty-space world input & no shortcut double-fire)
        player.DismissSub = layer.SubscribeToDismissed(data => OnDismissed(session, data));
        player.TriggerCmdSub = agent.Client.SubscribeToCommand("Trigger", CommandAction.Pressed, (CommandData data) =>
        {
            ++worldCmdCounter;
            Log.Write(LogLevel.Info, "HudToolkitDemo",
                "WORLD_CMD#" + worldCmdCounter + " session=" + session + " cmd=Trigger action=" + data.Action);
        }, (CancelData cancel) => { });
        player.Action1CmdSub = agent.Client.SubscribeToCommand("Action1", CommandAction.Pressed, (CommandData data) =>
        {
            ++worldCmdCounter;
            Log.Write(LogLevel.Info, "HudToolkitDemo",
                "WORLD_CMD#" + worldCmdCounter + " session=" + session + " cmd=Action1 action=" + data.Action);
        }, (CancelData cancel) => { });

        players[session] = player;
        RefreshSharedHud();
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "Built toolkit HUD for session=" + session + " sharedMode=" + ModeNames[sharedModeIndex] + " activePlayers=" + players.Count);
    }

    private void BuildRoundPanel(PlayerState player, HudLayer layer, SessionId session)
    {
        player.RoundPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 560,
            Height = 286,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.RoundPanel.Padding = 24f;
        player.RoundPanel.CornerRadius = 16f;
        player.RoundPanel.Background = new Color(0.13f, 0.17f, 0.21f, 0.94f);
        player.RoundPanel.BorderColor = new Color(1f, 1f, 1f, 0.28f);
        player.RoundPanel.BorderWidth = 1f;
        player.RoundPanel.Visible = false;

        HudText title = CreateText(layer, "Round 3 complete",
            HudAnchor.TopLeft, HudAnchor.TopLeft, 0, 0, 420, 34, 26, HudWeight.Bold, HudAlignment.Left,
            Color.White, HudSafeArea.PlatformSafe);
        title.Parent = player.RoundPanel;
        title.Visible = true;

        player.RoundSubtitle = CreateText(layer, "Next round starts in 0:20 - 0 of 1 ready",
            HudAnchor.TopLeft, HudAnchor.TopLeft, 0, 38, 480, 22, 15, HudWeight.Normal, HudAlignment.Left,
            new Color(0.80f, 0.86f, 0.90f, 0.92f), HudSafeArea.PlatformSafe);
        player.RoundSubtitle.Parent = player.RoundPanel;
        player.RoundSubtitle.Visible = true;

        HudPanel coralCard = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 74,
            Width = 248,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        coralCard.Parent = player.RoundPanel;
        coralCard.Padding = 12f;
        coralCard.CornerRadius = 8f;
        coralCard.Background = new Color(0.08f, 0.11f, 0.14f, 0.82f);
        coralCard.BorderColor = new Color(1f, 1f, 1f, 0.12f);
        coralCard.BorderWidth = 1f;
        coralCard.Visible = true;

        HudImage coralIcon = layer.CreateImage(new HudLayout { Anchor = HudAnchor.CenterLeft, Pivot = HudAnchor.CenterLeft, Width = 20, Height = 20 });
        coralIcon.Parent = coralCard;
        coralIcon.Icon = "target";
        coralIcon.Visible = true;

        HudText coralName = CreateText(layer, "Coral",
            HudAnchor.CenterLeft, HudAnchor.CenterLeft, 28, 0, 100, 24, 17, HudWeight.Bold, HudAlignment.Left,
            new Color(0.98f, 0.56f, 0.48f, 1f), HudSafeArea.PlatformSafe);
        coralName.Parent = coralCard;
        coralName.Visible = true;

        HudText coralScoreText = CreateText(layer, coralScore.ToString(),
            HudAnchor.CenterRight, HudAnchor.CenterRight, 0, 0, 72, 32, 26, HudWeight.Bold, HudAlignment.Right,
            Color.White, HudSafeArea.PlatformSafe);
        coralScoreText.Parent = coralCard;
        coralScoreText.Visible = true;

        HudPanel tealCard = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 74,
            Width = 248,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        tealCard.Parent = player.RoundPanel;
        tealCard.Padding = 12f;
        tealCard.CornerRadius = 8f;
        tealCard.Background = new Color(0.08f, 0.11f, 0.14f, 0.82f);
        tealCard.BorderColor = new Color(1f, 1f, 1f, 0.12f);
        tealCard.BorderWidth = 1f;
        tealCard.Visible = true;

        HudImage tealIcon = layer.CreateImage(new HudLayout { Anchor = HudAnchor.CenterLeft, Pivot = HudAnchor.CenterLeft, Width = 20, Height = 20 });
        tealIcon.Parent = tealCard;
        tealIcon.Icon = "eye";
        tealIcon.Visible = true;

        HudText tealName = CreateText(layer, "Teal",
            HudAnchor.CenterLeft, HudAnchor.CenterLeft, 28, 0, 100, 24, 17, HudWeight.Bold, HudAlignment.Left,
            new Color(0.35f, 0.88f, 0.72f, 1f), HudSafeArea.PlatformSafe);
        tealName.Parent = tealCard;
        tealName.Visible = true;

        HudText tealScoreText = CreateText(layer, tealScore.ToString(),
            HudAnchor.CenterRight, HudAnchor.CenterRight, 0, 0, 72, 32, 26, HudWeight.Bold, HudAlignment.Right,
            Color.White, HudSafeArea.PlatformSafe);
        tealScoreText.Parent = tealCard;
        tealScoreText.Visible = true;

        player.RoundProgress = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 148,
            Width = 512,
            Height = 8,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.RoundProgress.Parent = player.RoundPanel;
        player.RoundProgress.FillColor = new Color(0.106f, 0.741f, 0.816f, 1f);
        player.RoundProgress.TrackColor = new Color(0.09f, 0.12f, 0.15f, 0.85f);
        player.RoundProgress.Value = 0.58f;
        player.RoundProgress.Visible = true;

        HudStack actions = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = 0,
            Width = 500,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        actions.Parent = player.RoundPanel;
        actions.Orientation = HudStackOrientation.Horizontal;
        actions.Spacing = 12f;
        actions.AutoSize = true;
        actions.Visible = true;

        player.ReadyButton = layer.CreateButton(new HudLayout { Width = 156, Height = 52, SafeArea = HudSafeArea.PlatformSafe });
        player.ReadyButton.Parent = actions;
        player.ReadyButton.ChildOrder = 0;
        player.ReadyButton.Text = "Ready";
        player.ReadyButton.Style = HudButtonStyle.Primary;
        player.ReadyButton.SubscribeToClick(data => OnRoundReadyClick(session, data));
        player.ReadyButton.Visible = true;

        player.TeamButton = layer.CreateButton(new HudLayout { Width = 176, Height = 52, SafeArea = HudSafeArea.PlatformSafe });
        player.TeamButton.Parent = actions;
        player.TeamButton.ChildOrder = 1;
        player.TeamButton.Text = "Change Team";
        player.TeamButton.Style = HudButtonStyle.Secondary;
        player.TeamButton.SubscribeToClick(data => OnRoundTeamClick(session, data));
        player.TeamButton.Visible = true;

        player.LeaveButton = layer.CreateButton(new HudLayout { Width = 140, Height = 52, SafeArea = HudSafeArea.PlatformSafe });
        player.LeaveButton.Parent = actions;
        player.LeaveButton.ChildOrder = 2;
        player.LeaveButton.Text = "Leave";
        player.LeaveButton.Style = HudButtonStyle.Quiet;
        player.LeaveButton.SubscribeToClick(data => OnRoundLeaveClick(session, data));
        player.LeaveButton.Visible = true;
    }

    private void SetRoundPanelMode(PlayerState player, bool showPanel)
    {
        player.RoundPanelVisible = showPanel;
        player.RoundPanel.Visible = showPanel;
        player.ModePanel.Visible = !showPanel;
        player.PaletteStack.Visible = !showPanel;
        player.ActionStack.Visible = !showPanel;
        player.MenuHeading.Visible = !showPanel;
        for (int i = 0; i < 4; ++i)
        {
            player.MenuButtons[i].Visible = !showPanel;
        }
    }

    private void OnModeSelectionChanged(SessionId session, HudSelectionChangedData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++selectionCounter;
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "SELECTION_CHANGED#" + selectionCounter + " session=" + session +
            " stack=" + data.StackId + " selected=" + data.SelectedElementId +
            " rev=" + data.SelectionRevision + " seq=" + data.Sequence);
    }

    private void OnModeClick(SessionId session, int modeIdx, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=" + ModeNames[modeIdx] + " session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);

        // Selecting Photo demonstrates authoritative script override back to Build.
        if (modeIdx == 2)
        {
            player.ModeIndex = 1;
            Log.Write(LogLevel.Info, "HudToolkitDemo",
                "SCRIPT_OVERRIDE session=" + session + " requested=Photo overridden=Build seq=" + data.Sequence);
        }
        else
        {
            player.ModeIndex = modeIdx;
        }
        sharedModeIndex = player.ModeIndex;
        foreach (PlayerState p in players.Values)
        {
            p.ModeIndex = sharedModeIndex;
            p.ModeStack.SelectedButton = p.ModeButtons[sharedModeIndex];
        }
        RefreshSharedHud();
    }

    private void OnPaletteClick(SessionId session, int idx, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        player.PaletteIndex = idx;
        for (int i = 0; i < 4; ++i)
        {
            player.PaletteButtons[i].Selected = (i == idx);
        }
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=palette:" + PaletteIcons[idx] + " session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnActionClick(SessionId session, int idx, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        if (idx == 0)
        {
            player.PlaceCount += 1;
            player.ActionButtons[0].Badge = player.PlaceCount.ToString();
        }
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=" + ActionNames[idx] + " session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnMenuClick(SessionId session, int idx, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        string[] names = new[] { "Resume", "Shop", "Game settings", "Leave game" };
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=" + names[idx] + " session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);

        if (idx == 1)
        {
            SetRoundPanelMode(player, !player.RoundPanelVisible);
        }
        else if (idx == 2)
        {
            player.OverflowVisible = !player.OverflowVisible;
            player.OverflowProbe.Visible = player.OverflowVisible;
        }
        else if (idx == 3)
        {
            RemovePlayerState(session, true);
        }
        else
        {
            for (int i = 0; i < 3; ++i)
            {
                player.MenuButtons[i].Selected = (i == idx);
            }
        }
    }

    private void OnRoundReadyClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        player.IsReady = !player.IsReady;
        player.ReadyButton.Selected = player.IsReady;
        player.ReadyButton.Text = player.IsReady ? "Ready!" : "Ready";
        RefreshSharedHud();
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=Ready session=" + session + " isReady=" + player.IsReady +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnRoundTeamClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        player.TeamIndex = (player.TeamIndex + 1) % 2;
        player.TeamButton.Text = player.TeamIndex == 0 ? "Team: Coral" : "Team: Teal";
        player.TeamButton.Selected = (player.TeamIndex == 1);
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=ChangeTeam session=" + session + " team=" + player.TeamIndex +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnRoundLeaveClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        SetRoundPanelMode(player, false);
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "CLICK#" + clickCounter + " button=Leave session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnDismissed(SessionId session, HudDismissedData data)
    {
        if (data.SessionId != session) return;
        ++dismissCounter;
        Log.Write(LogLevel.Info, "HudToolkitDemo",
            "DISMISSED#" + dismissCounter + " session=" + session + " layer=" + data.LayerId +
            " reason=" + data.Reason + " panel=" + data.PanelId + " modalReq=" + data.ModalRequest + " seq=" + data.Sequence);
    }

    private void OnChatMessage(ChatData data)
    {
        PlayerState player;
        if (!players.TryGetValue(data.SourceId, out player)) return;
        string msg = (data.Message ?? "").Trim();
        if (msg == "/panel on") SetRoundPanelMode(player, true);
        else if (msg == "/panel off") SetRoundPanelMode(player, false);
        else if (msg == "/overflow") { player.OverflowVisible = true; player.OverflowProbe.Visible = true; }
        else if (msg == "/theme native")
        {
            ScenePrivate.Hud.ClearTheme();
            Log.Write(LogLevel.Info, "HudToolkitDemo", "THEME_SET theme=Native");
        }
        else if (msg == "/theme racing")
        {
            ScenePrivate.Hud.SetTheme(HudTheme.Racing);
            Log.Write(LogLevel.Info, "HudToolkitDemo", "THEME_SET theme=Racing");
        }
        else if (msg == "/theme fantasy")
        {
            ScenePrivate.Hud.SetTheme(HudTheme.Fantasy);
            Log.Write(LogLevel.Info, "HudToolkitDemo", "THEME_SET theme=Fantasy");
        }
        else if (msg == "/theme cozy")
        {
            ScenePrivate.Hud.SetTheme(HudTheme.Cozy);
            Log.Write(LogLevel.Info, "HudToolkitDemo", "THEME_SET theme=Cozy");
        }
    }

    private void OnUserRemoved(UserData data)
    {
        RemovePlayerState(data.User, false);
    }

    private void RemovePlayerState(SessionId session, bool disposeLayer)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player)) return;
        players.Remove(session);
        if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
        if (player.SelectionSub != null) { player.SelectionSub.Unsubscribe(); player.SelectionSub = null; }
        if (player.TriggerCmdSub != null) { player.TriggerCmdSub.Unsubscribe(); player.TriggerCmdSub = null; }
        if (player.Action1CmdSub != null) { player.Action1CmdSub.Unsubscribe(); player.Action1CmdSub = null; }
        if (disposeLayer)
        {
            if (player.SideMenu != null) player.SideMenu.Dispose();
            if (player.Layer != null) player.Layer.Dispose();
        }
        RefreshSharedHud();
    }

    private void RefreshSharedHud()
    {
        int total = players.Count;
        int ready = 0;
        foreach (PlayerState p in players.Values)
        {
            if (p.IsReady) ++ready;
        }
        if (passiveTitle != null)
        {
            passiveTitle.Text = "Toolkit Status - " + ModeNames[sharedModeIndex] + " (" + ready + "/" + total + " ready)";
        }
        if (passiveProgress != null)
        {
            passiveProgress.Value = total > 0 ? Math.Max(0.25f, (float)ready / total) : 0.65f;
        }
        foreach (PlayerState p in players.Values)
        {
            if (p.RoundSubtitle != null)
            {
                p.RoundSubtitle.Text = "Next round starts in 0:20 - " + ready + " of " + total + " ready";
            }
            if (p.RoundProgress != null)
            {
                p.RoundProgress.Value = total > 0 ? Math.Max(0.20f, (float)ready / total) : 0.58f;
            }
        }
    }

    private static HudText CreateText(HudLayer layer, string text, HudAnchor anchor, HudAnchor pivot,
        float x, float y, float w, float h, float fontSize, HudWeight weight, HudAlignment alignment,
        Color color, HudSafeArea safeArea)
    {
        HudText el = layer.CreateText(new HudLayout
        {
            Anchor = anchor,
            Pivot = pivot,
            OffsetX = x,
            OffsetY = y,
            Width = w,
            Height = h,
            SafeArea = safeArea,
        });
        el.Text = text;
        el.FontSize = fontSize;
        el.Weight = weight;
        el.Alignment = alignment;
        el.Color = color;
        return el;
    }
}
