/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>M3a game-themes live exit demo reproducing Concepts 03 (Racing), 04 (Cozy fishing),
/// and 02 (Fantasy adventure without portrait) using only the public Sansar.Simulation HUD API
/// and ScriptLibrary.Hud kits, plus live owner-theme switching, layer override/clear,
/// explicit legacy style retention/InheritTheme, deliberate contrast correction warnings,
/// cooldown completion, modal Esc/VR panels, and kit inheritance.</summary>
public class HudThemesDemo : SceneObjectScript
{
    private const string ModeRacing = "racing";
    private const string ModeCozy = "cozy";
    private const string ModeFantasy = "fantasy";

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal AgentPrivate Agent;
        internal HudLayer MainLayer;
        internal HudLayer OverrideLayer;
        internal HudLayer FutureLayer;
        internal IEventSubscription DismissSub;
        internal IEventSubscription TriggerCmdSub;
        internal IEventSubscription Action1CmdSub;

        // Racing private controls
        internal HudButton RestartButton;
        internal HudButton LeaveRaceButton;
        internal HudText LapNumberText;
        internal int RestartCount;

        // Cozy private controls
        internal HudButton BaitSlot;
        internal HudButton TackleBoxButton;
        internal HudButton CastButton;
        internal HudText FishCaughtValue;
        internal int FishCaught = 7;
        internal int BaitCount = 12;

        // Fantasy private controls
        internal HudButton TalkButton;
        internal HudButton[] AbilitySlots = new HudButton[5];
        internal HudButton MapButton;
        internal HudButton PackButton;
        internal int PotionCount = 3;

        // Shared modal panel (Esc / VR ray test)
        internal HudPanel ModalPanel;
        internal HudButton ModalConfirmButton;
        internal HudButton ModalCloseButton;
        internal bool ModalOpen;

        // Layer override / explicit / contrast / kit probe layer
        internal HudPanel ProbePanel;
        internal HudText ProbeTitle;
        internal HudText ProbeStatus;
        internal HudProgress ProbeProgress;
        internal HudStack ProbeButtonStack;
        internal HudButton ProbeActionButton;
        internal HudButton ProbeCancelButton;
        internal bool ProbeVisible;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private HudLayer broadcastLayer;
    private string currentMode = ModeRacing;
    private string currentOwnerThemeName = "Racing";
    private int clickCounter;
    private int dismissCounter;
    private int worldCmdCounter;

    // Broadcast racing refs for digits check
    private HudText raceTimeText;
    private HudText speedText;

    /// <summary>Initializes the shared broadcast HUD and per-player themed controls.</summary>
    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, data => AddPlayer(ScenePrivate.FindAgent(data.User)));
        ScenePrivate.User.Subscribe(User.RemoveUser, data => RemovePlayer(data.User, false));
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);

        ApplyOwnerTheme(ModeRacing);
        RebuildBroadcast();
        foreach (AgentPrivate agent in ScenePrivate.GetAgents())
        {
            AddPlayer(agent);
        }
        Log.Write(LogLevel.Info, "HudThemesDemo", "Initialized M3a themes demo mode=" + currentMode + " theme=" + currentOwnerThemeName);
    }

    private static float SrgbToLinear(int channel)
    {
        double v = channel / 255.0;
        return (float)(v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4));
    }

    private static Color LinearRgb(int hex, float alpha = 1f)
    {
        return new Color(
            SrgbToLinear((hex >> 16) & 255),
            SrgbToLinear((hex >> 8) & 255),
            SrgbToLinear(hex & 255),
            alpha);
    }

    private static HudTheme ThemeByName(string name, out string canonical)
    {
        string key = (name ?? "").Trim().ToLowerInvariant();
        if (key == "fantasy") { canonical = "Fantasy"; return HudTheme.Fantasy; }
        if (key == "racing") { canonical = "Racing"; return HudTheme.Racing; }
        if (key == "cozy") { canonical = "Cozy"; return HudTheme.Cozy; }
        canonical = "Native";
        return HudTheme.Native;
    }

    private void ApplyOwnerTheme(string themeName)
    {
        string canonical;
        HudTheme theme = ThemeByName(themeName, out canonical);
        currentOwnerThemeName = canonical;
        if (canonical == "Native")
        {
            ScenePrivate.Hud.ClearTheme();
        }
        else
        {
            ScenePrivate.Hud.SetTheme(theme);
        }
        Log.Write(LogLevel.Info, "HudThemesDemo", "OWNER_THEME theme=" + canonical);
    }

    private void SwitchMode(string mode)
    {
        string key = (mode ?? "").Trim().ToLowerInvariant();
        if (key != ModeRacing && key != ModeCozy && key != ModeFantasy) return;
        currentMode = key;
        ApplyOwnerTheme(key);
        RebuildBroadcast();
        foreach (PlayerState player in players.Values)
        {
            RebuildPlayerMain(player);
        }
        Log.Write(LogLevel.Info, "HudThemesDemo", "MODE_SWITCH mode=" + currentMode + " players=" + players.Count);
    }

    private void RebuildBroadcast()
    {
        raceTimeText = null;
        speedText = null;
        if (broadcastLayer != null)
        {
            broadcastLayer.Dispose();
            broadcastLayer = null;
        }
        broadcastLayer = ScenePrivate.Hud.CreateLayer("themes-broadcast-" + currentMode);
        if (currentMode == ModeRacing) BuildRacingBroadcast(broadcastLayer);
        else if (currentMode == ModeCozy) BuildCozyBroadcast(broadcastLayer);
        else BuildFantasyBroadcast(broadcastLayer);
    }

    // =========================================================================
    // Concept 03 — Racing (slant, rival/player/finish markers, stable digits)
    // =========================================================================
    private void BuildRacingBroadcast(HudLayer layer)
    {
        // TopLeft Position slab (slant + AccentStripe via Racing theme)
        HudPanel posPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 28,
            Width = 240,
            Height = 132,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        posPanel.Visible = true;

        HudText posLabel = CreateThemedText(layer, posPanel, "POSITION", 24, 0, 140, 20, 13, HudWeight.Bold, HudAlignment.Left);
        posLabel.Visible = true;

        HudText posBig = CreateThemedText(layer, posPanel, "2", 24, 18, 70, 82, 74, HudWeight.Bold, HudAlignment.Left);
        posBig.Visible = true;

        HudText posSuffix = CreateThemedText(layer, posPanel, "ND", 78, 24, 52, 34, 24, HudWeight.Bold, HudAlignment.Left);
        posSuffix.Visible = true;

        HudText posTotal = CreateThemedText(layer, posPanel, "/ 8", 132, 52, 64, 34, 26, HudWeight.Bold, HudAlignment.Left);
        posTotal.Visible = true;

        // TopCenter Lap + New Best Lap + Track Progress with Rival / Player / Finish markers
        HudPanel lapPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopLeft,
            OffsetX = -300,
            OffsetY = 64,
            Width = 184,
            Height = 54,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        lapPanel.Visible = true;
        CreateThemedText(layer, lapPanel, "LAP", 16, 8, 42, 24, 13, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, lapPanel, "2 / 3", 62, 0, 96, 36, 28, HudWeight.Bold, HudAlignment.Left).Visible = true;

        HudPanel bestBanner = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopRight,
            OffsetX = 300,
            OffsetY = 64,
            Width = 236,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        // Explicit accent banner colour to match Concept 03's lime "NEW BEST LAP" callout.
        bestBanner.Background = LinearRgb(0xE4FF1A, 1f);
        bestBanner.Visible = true;

        HudImage boltIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 16,
            OffsetY = 2,
            Width = 20,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        boltIcon.Parent = bestBanner;
        boltIcon.Icon = "play";
        boltIcon.Visible = true;

        HudText bestBannerTxt = CreateThemedText(layer, bestBanner, "NEW BEST LAP", 40, 0, 162, 26, 18, HudWeight.Bold, HudAlignment.Left);
        bestBannerTxt.Color = LinearRgb(0x080A0D, 1f);
        bestBannerTxt.Outline = false;
        bestBannerTxt.Visible = true;

        HudProgress track = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 132,
            Width = 600,
            Height = 14,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        track.Value = 0.62f;
        track.SetMarkers(new[]
        {
            new HudProgressMarker(0.33f, HudProgressMarkerKind.Rival),
            new HudProgressMarker(0.38f, HudProgressMarkerKind.Rival),
            new HudProgressMarker(0.55f, HudProgressMarkerKind.Rival),
            new HudProgressMarker(0.71f, HudProgressMarkerKind.Rival),
            new HudProgressMarker(0.62f, HudProgressMarkerKind.Player),
            new HudProgressMarker(1.00f, HudProgressMarkerKind.Finish),
        });
        track.Visible = true;

        CreateThemedText(layer, null, "START", -240, 154, 120, 22, 13, HudWeight.Bold, HudAlignment.Left,
            HudAnchor.TopCenter, HudAnchor.TopCenter).Visible = true;
        CreateThemedText(layer, null, "SECTOR 2 · 62%", 0, 154, 200, 22, 13, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.TopCenter, HudAnchor.TopCenter).Visible = true;
        CreateThemedText(layer, null, "FINISH", 240, 154, 120, 22, 13, HudWeight.Bold, HudAlignment.Right,
            HudAnchor.TopCenter, HudAnchor.TopCenter).Visible = true;

        // TopRight Race Time panel (tabular digits)
        HudPanel timePanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = -32,
            OffsetY = 28,
            Width = 364,
            Height = 166,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        timePanel.Visible = true;
        CreateThemedText(layer, timePanel, "RACE TIME", 28, 0, 180, 20, 13, HudWeight.Bold, HudAlignment.Left).Visible = true;
        raceTimeText = CreateThemedText(layer, timePanel, "1:24.386", 28, 20, 290, 62, 54, HudWeight.Bold, HudAlignment.Left);
        raceTimeText.Visible = true;
        CreateThemedText(layer, timePanel, "BEST", 20, 88, 90, 24, 14, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, timePanel, "0:41.902", 120, 84, 196, 26, 20, HudWeight.Bold, HudAlignment.Right).Visible = true;
        CreateThemedText(layer, timePanel, "LAST", 20, 116, 90, 24, 14, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, timePanel, "0:42.314  -0.412", 120, 112, 196, 26, 18, HudWeight.Bold, HudAlignment.Right).Visible = true;

        // BottomRight Speed + Boost panel
        HudPanel speedPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -32,
            OffsetY = -40,
            Width = 340,
            Height = 136,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        speedPanel.Visible = true;
        speedText = CreateThemedText(layer, speedPanel, "187", 10, 0, 220, 74, 68, HudWeight.Bold, HudAlignment.Right);
        speedText.Visible = true;
        CreateThemedText(layer, speedPanel, "KM/H", 236, 44, 68, 24, 14, HudWeight.Bold, HudAlignment.Left).Visible = true;
        HudText boostLabel = CreateThemedText(layer, speedPanel, "BOOST", 10, 82, 68, 22, 13, HudWeight.Bold, HudAlignment.Left);
        boostLabel.Color = LinearRgb(0xE4FF1A, 1f);
        boostLabel.Visible = true;
        HudProgress boostBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 84,
            OffsetY = 86,
            Width = 216,
            Height = 12,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        boostBar.Parent = speedPanel;
        boostBar.Value = 0.72f;
        boostBar.Visible = true;
    }

    private void BuildRacingPrivate(PlayerState player, HudLayer layer)
    {
        HudStack btnStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 28,
            OffsetY = -44,
            Width = 390,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        btnStack.Orientation = HudStackOrientation.Horizontal;
        btnStack.Spacing = 22f;
        btnStack.AutoSize = true;
        btnStack.Visible = true;

        player.RestartButton = layer.CreateButton(new HudLayout
        {
            Width = 196,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.RestartButton.Parent = btnStack;
        player.RestartButton.ChildOrder = 0;
        player.RestartButton.Text = "RESTART";
        player.RestartButton.Icon = "rotate";
        player.RestartButton.Style = HudButtonStyle.Secondary;
        player.RestartButton.Shortcut = HudShortcut.Action1;
        player.RestartButton.Tooltip = "Restart race lap (1)";
        player.RestartButton.SubscribeToClick(data => OnRacingRestartClick(player.Session, data));
        player.RestartButton.Visible = true;

        player.LeaveRaceButton = layer.CreateButton(new HudLayout
        {
            Width = 172,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.LeaveRaceButton.Parent = btnStack;
        player.LeaveRaceButton.ChildOrder = 1;
        player.LeaveRaceButton.Text = "LEAVE RACE";
        player.LeaveRaceButton.Style = HudButtonStyle.Quiet;
        player.LeaveRaceButton.Tooltip = "Leave current race";
        player.LeaveRaceButton.SubscribeToClick(data => OnRacingLeaveClick(player.Session, data));
        player.LeaveRaceButton.Visible = true;

        player.LapNumberText = CreateThemedText(layer, null, "Restarts: 0", 28, -108, 220, 24, 14, HudWeight.Bold, HudAlignment.Left,
            HudAnchor.BottomLeft, HudAnchor.BottomLeft);
        player.LapNumberText.Visible = true;
    }

    // =========================================================================
    // Concept 04 — Cozy Fishing (light surfaces, lip, orange range)
    // =========================================================================
    private void BuildCozyBroadcast(HudLayer layer)
    {
        // TopCenter toast pill (below Game UI mode chip)
        HudPanel toast = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 64,
            Width = 376,
            Height = 82,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        toast.CornerRadius = 32f;
        toast.Visible = true;

        HudImage toastIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 4,
            OffsetY = 0,
            Width = 28,
            Height = 28,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        toastIcon.Parent = toast;
        toastIcon.Icon = "eye";
        toastIcon.Visible = true;

        CreateThemedText(layer, toast, "Something is biting!", 44, 0, 270, 24, 18, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, toast, "Keep the float inside the orange zone", 44, 24, 276, 20, 13, HudWeight.Normal, HudAlignment.Left).Visible = true;

        // TopRight Today's catch card
        HudPanel catchCard = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = -32,
            OffsetY = 32,
            Width = 336,
            Height = 278,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        catchCard.Visible = true;

        CreateThemedText(layer, catchCard, "Today's catch", 0, 0, 240, 28, 21, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, catchCard, "Lagoon · evening", 0, 28, 220, 20, 14, HudWeight.Normal, HudAlignment.Left).Visible = true;

        HudImage leafIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 2,
            Width = 24,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        leafIcon.Parent = catchCard;
        leafIcon.Icon = "brush";
        leafIcon.Visible = true;

        AddCozyRule(layer, catchCard, 58, 300);
        CreateThemedText(layer, catchCard, "Fish caught", 0, 66, 180, 24, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, catchCard, "7", 190, 64, 110, 26, 18, HudWeight.Bold, HudAlignment.Right).Visible = true;

        AddCozyRule(layer, catchCard, 98, 300);
        CreateThemedText(layer, catchCard, "Biggest", 0, 106, 180, 24, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, catchCard, "2.4 kg", 190, 104, 110, 26, 18, HudWeight.Bold, HudAlignment.Right).Visible = true;

        AddCozyRule(layer, catchCard, 138, 300);
        CreateThemedText(layer, catchCard, "Coins", 0, 146, 180, 24, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, catchCard, "340", 190, 144, 110, 26, 18, HudWeight.Bold, HudAlignment.Right).Visible = true;

        AddCozyRule(layer, catchCard, 178, 300);
        CreateThemedText(layer, catchCard, "Fish journal", 0, 188, 180, 20, 14, HudWeight.Normal, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, catchCard, "12 / 40", 190, 188, 110, 20, 14, HudWeight.Normal, HudAlignment.Right).Visible = true;

        HudProgress journalBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 216,
            Width = 300,
            Height = 14,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        journalBar.Parent = catchCard;
        journalBar.Value = 0.30f;
        // Explicit legacy fill override matching Concept 04's warm orange journal bar.
        journalBar.FillColor = LinearRgb(0xF2A65A, 1f);
        journalBar.Visible = true;

        // BottomCenter Reeling In panel with explicit orange SetRange + Player marker
        HudPanel reelPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -40,
            Width = 600,
            Height = 144,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        reelPanel.Visible = true;

        CreateThemedText(layer, reelPanel, "Reeling in...", 0, 0, 320, 28, 21, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, reelPanel, "68%", 460, 4, 100, 24, 16, HudWeight.Bold, HudAlignment.Right).Visible = true;

        HudProgress reelBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 40,
            Width = 564,
            Height = 26,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        reelBar.Parent = reelPanel;
        reelBar.Value = 0.68f;
        reelBar.SetRange(0.52f, 0.74f, LinearRgb(0xF2A65A, 1f));
        reelBar.SetMarkers(new[]
        {
            new HudProgressMarker(0.61f, HudProgressMarkerKind.Player),
        });
        reelBar.Visible = true;

        CreateThemedText(layer, reelPanel, "Hold Space to reel · release to give line", 0, 82, 564, 22, 14, HudWeight.Normal, HudAlignment.Center).Visible = true;
    }

    private void BuildCozyPrivate(PlayerState player, HudLayer layer)
    {
        // BottomLeft Current Bait card with Slot + Rod durability bar
        HudPanel baitPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 28,
            OffsetY = -40,
            Width = 310,
            Height = 132,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        baitPanel.Visible = true;

        player.BaitSlot = layer.CreateButton(HudButtonVariant.Slot);
        player.BaitSlot.Layout = new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 84,
            Height = 84,
            SafeArea = HudSafeArea.PlatformSafe,
        };
        player.BaitSlot.Parent = baitPanel;
        player.BaitSlot.Icon = "target";
        player.BaitSlot.Badge = "x" + player.BaitCount;
        player.BaitSlot.Tooltip = "Use Glow Worm bait";
        player.BaitSlot.SubscribeToClick(data => OnCozyBaitClick(player.Session, data));
        player.BaitSlot.Visible = true;

        CreateThemedText(layer, baitPanel, "Current bait", 100, 6, 170, 20, 14, HudWeight.Normal, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, baitPanel, "Glow Worm", 100, 28, 170, 28, 20, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, baitPanel, "Rod", 100, 64, 42, 20, 14, HudWeight.Normal, HudAlignment.Left).Visible = true;

        HudProgress rodBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 148,
            OffsetY = 69,
            Width = 112,
            Height = 10,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        rodBar.Parent = baitPanel;
        rodBar.Value = 0.80f;
        rodBar.Visible = true;

        // BottomRight Lip-elevated buttons: Tackle Box (Secondary) + Cast (Primary, disabled initially)
        HudStack rightStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -32,
            OffsetY = -44,
            Width = 180,
            Height = 128,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        rightStack.Orientation = HudStackOrientation.Vertical;
        rightStack.Spacing = 14f;
        rightStack.AutoSize = true;
        rightStack.Visible = true;

        player.TackleBoxButton = layer.CreateButton(new HudLayout
        {
            Width = 176,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.TackleBoxButton.Parent = rightStack;
        player.TackleBoxButton.ChildOrder = 0;
        player.TackleBoxButton.Text = "Tackle Box";
        player.TackleBoxButton.Icon = "box";
        player.TackleBoxButton.Style = HudButtonStyle.Secondary;
        player.TackleBoxButton.Shortcut = HudShortcut.Action1;
        player.TackleBoxButton.Tooltip = "Toggle Cast readiness (1)";
        player.TackleBoxButton.SubscribeToClick(data => OnCozyTackleClick(player.Session, data));
        player.TackleBoxButton.Visible = true;

        player.CastButton = layer.CreateButton(new HudLayout
        {
            Width = 176,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.CastButton.Parent = rightStack;
        player.CastButton.ChildOrder = 1;
        player.CastButton.Text = "Cast";
        player.CastButton.Icon = "play";
        player.CastButton.Style = HudButtonStyle.Primary;
        player.CastButton.Enabled = false;
        player.CastButton.Tooltip = "Cast fishing line";
        player.CastButton.SubscribeToClick(data => OnCozyCastClick(player.Session, data));
        player.CastButton.Visible = true;

        player.FishCaughtValue = CreateThemedText(layer, null, "Session catches: " + player.FishCaught,
            -32, -190, 220, 22, 14, HudWeight.Bold, HudAlignment.Right,
            HudAnchor.BottomRight, HudAnchor.BottomRight);
        player.FishCaughtValue.Visible = true;
    }

    // =========================================================================
    // Concept 02 — Fantasy Adventure (no portrait; quest/action/ability bar)
    // =========================================================================
    private void BuildFantasyBroadcast(HudLayer layer)
    {
        // TopLeft Player Vitals (portrait intentionally omitted per M3a scope)
        CreateThemedText(layer, null, "Wren Ashdown   Lv. 12", 28, 28, 340, 30, 22, HudWeight.Bold, HudAlignment.Left,
            HudAnchor.TopLeft, HudAnchor.TopLeft).Visible = true;

        HudImage hpIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 28,
            OffsetY = 66,
            Width = 18,
            Height = 18,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        hpIcon.Icon = "target";
        hpIcon.Visible = true;

        HudProgress hpBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 54,
            OffsetY = 67,
            Width = 300,
            Height = 16,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        hpBar.Value = 164f / 220f;
        hpBar.FillColor = LinearRgb(0xC2412E, 1f);
        hpBar.Visible = true;

        CreateThemedText(layer, null, "164 / 220", 264, 66, 86, 18, 12, HudWeight.Bold, HudAlignment.Right,
            HudAnchor.TopLeft, HudAnchor.TopLeft).Visible = true;

        HudImage mpIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 28,
            OffsetY = 92,
            Width = 18,
            Height = 18,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        mpIcon.Icon = "eye";
        mpIcon.Visible = true;

        HudProgress mpBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 54,
            OffsetY = 93,
            Width = 240,
            Height = 16,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        mpBar.Value = 72f / 120f;
        mpBar.FillColor = LinearRgb(0x4C7FCC, 1f);
        mpBar.Visible = true;

        CreateThemedText(layer, null, "72 / 120", 204, 92, 86, 18, 12, HudWeight.Bold, HudAlignment.Right,
            HudAnchor.TopLeft, HudAnchor.TopLeft).Visible = true;

        // TopRight Quest Tracker Panel (DoubleRule via Fantasy theme)
        HudPanel quest = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = -32,
            OffsetY = 28,
            Width = 400,
            Height = 264,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        quest.Visible = true;

        HudText activeLabel = CreateThemedText(layer, quest, "ACTIVE QUEST", 0, 0, 220, 20, 12, HudWeight.Bold, HudAlignment.Left);
        activeLabel.Color = LinearRgb(0xD9B36A, 1f);
        activeLabel.Visible = true;

        HudImage scrollIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 0,
            Width = 20,
            Height = 20,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        scrollIcon.Parent = quest;
        scrollIcon.Icon = "build";
        scrollIcon.Visible = true;

        CreateThemedText(layer, quest, "The Lantern Road", 0, 22, 350, 30, 23, HudWeight.Bold, HudAlignment.Left).Visible = true;
        AddFantasyRule(layer, quest, 58, 360);

        HudText obj1 = CreateThemedText(layer, quest, "[x]  Speak with the caravan master", 0, 68, 360, 22, 15, HudWeight.Normal, HudAlignment.Left);
        obj1.Opacity = 0.72f;
        obj1.Visible = true;

        CreateThemedText(layer, quest, "[ ]  Gather ember wisps", 0, 98, 280, 22, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        HudText objCount = CreateThemedText(layer, quest, "3 / 5", 290, 98, 70, 22, 16, HudWeight.Bold, HudAlignment.Right);
        objCount.Color = LinearRgb(0xD9B36A, 1f);
        objCount.Visible = true;

        HudProgress wispBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 28,
            OffsetY = 126,
            Width = 332,
            Height = 8,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        wispBar.Parent = quest;
        wispBar.Value = 0.60f;
        wispBar.Visible = true;

        CreateThemedText(layer, quest, "[ ]  Cross the rope bridge to the watch hut", 0, 146, 360, 22, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        AddFantasyRule(layer, quest, 182, 360);
        HudText reward = CreateThemedText(layer, quest, "Reward    120 coins  ·  Ember charm", 0, 192, 360, 22, 14, HudWeight.Bold, HudAlignment.Left);
        reward.Color = LinearRgb(0xD9B36A, 1f);
        reward.Visible = true;

        // Contextual Elder Maro caption above private Talk button
        CreateThemedText(layer, null, "Elder Maro", 180, 52, 220, 24, 18, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.Center, HudAnchor.Center).Visible = true;
        CreateThemedText(layer, null, "Caravan master", 180, 76, 220, 20, 14, HudWeight.Normal, HudAlignment.Center,
            HudAnchor.Center, HudAnchor.Center).Visible = true;

        // Bottom XP progress + caption under ability bar
        HudProgress xpBar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -42,
            Width = 420,
            Height = 6,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        xpBar.Value = 0.431f;
        xpBar.Visible = true;

        CreateThemedText(layer, null, "LEVEL 12 · 4,310 / 10,000 XP", 0, -16, 420, 20, 12, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.BottomCenter, HudAnchor.BottomCenter).Visible = true;
    }

    private void BuildFantasyPrivate(PlayerState player, HudLayer layer)
    {
        // Contextual TALK button (Primary DoubleRule with end diamonds + Interact key hint 'E')
        player.TalkButton = layer.CreateButton(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 180,
            OffsetY = 120,
            Width = 188,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.TalkButton.Text = "TALK";
        player.TalkButton.Icon = "hand";
        player.TalkButton.Style = HudButtonStyle.Primary;
        player.TalkButton.Shortcut = HudShortcut.Interact;
        player.TalkButton.Tooltip = "Speak with Elder Maro (E)";
        player.TalkButton.SubscribeToClick(data => OnFantasyTalkClick(player.Session, data));
        player.TalkButton.Visible = true;

        // BottomCenter Ability Bar (Panel + horizontal Stack of 5 Slot buttons)
        HudPanel abilityPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -58,
            Width = 436,
            Height = 110,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        abilityPanel.Visible = true;

        HudStack abilityStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 396,
            Height = 72,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        abilityStack.Parent = abilityPanel;
        abilityStack.Orientation = HudStackOrientation.Horizontal;
        abilityStack.Spacing = 12f;
        abilityStack.AutoSize = true;
        abilityStack.Visible = true;

        string[] slotIcons = { "target", "rotate", "brush", "build", "shop" };
        string[] slotTips =
        {
            "Strike (1)",
            "Volley — cooldown demo (2)",
            "Ember Spark (3)",
            "Aegis Ward — disabled (4)",
            "Healing Draught — count badge (5)"
        };
        HudShortcut[] slotKeys =
        {
            HudShortcut.Action1, HudShortcut.Action2, HudShortcut.Action3, HudShortcut.Action4, HudShortcut.Action5
        };

        for (int i = 0; i < 5; ++i)
        {
            int idx = i;
            HudButton slot = layer.CreateButton(HudButtonVariant.Slot);
            slot.Layout = new HudLayout
            {
                Width = 70,
                Height = 70,
                SafeArea = HudSafeArea.PlatformSafe,
            };
            slot.Parent = abilityStack;
            slot.ChildOrder = i;
            slot.Icon = slotIcons[i];
            slot.Shortcut = slotKeys[i];
            slot.Tooltip = slotTips[i];
            if (i == 0) slot.Selected = true;
            if (i == 1) slot.Cooldown(6.0, HudTimeFormat.SecondsCeil);
            if (i == 2) slot.Accent = LinearRgb(0xF2A65A, 1f);
            if (i == 3) slot.Enabled = false;
            if (i == 4) slot.Badge = player.PotionCount.ToString();
            slot.SubscribeToClick(data => OnFantasySlotClick(player.Session, idx, data));
            slot.Visible = true;
            player.AbilitySlots[i] = slot;
        }

        // BottomRight icon-only buttons: Map & Pack
        HudStack cornerIcons = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -32,
            OffsetY = -48,
            Width = 148,
            Height = 64,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        cornerIcons.Orientation = HudStackOrientation.Horizontal;
        cornerIcons.Spacing = 16f;
        cornerIcons.AutoSize = true;
        cornerIcons.Visible = true;

        player.MapButton = layer.CreateButton(new HudLayout
        {
            Width = 56,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MapButton.Parent = cornerIcons;
        player.MapButton.ChildOrder = 0;
        player.MapButton.Text = "";
        player.MapButton.Icon = "grid";
        player.MapButton.Style = HudButtonStyle.Secondary;
        player.MapButton.Shortcut = HudShortcut.Action6;
        player.MapButton.Tooltip = "World Map (6)";
        player.MapButton.SubscribeToClick(data => OnFantasyCornerClick(player.Session, "Map", data));
        player.MapButton.Visible = true;

        player.PackButton = layer.CreateButton(new HudLayout
        {
            Width = 56,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.PackButton.Parent = cornerIcons;
        player.PackButton.ChildOrder = 1;
        player.PackButton.Text = "";
        player.PackButton.Icon = "box";
        player.PackButton.Style = HudButtonStyle.Secondary;
        player.PackButton.Shortcut = HudShortcut.Action7;
        player.PackButton.Tooltip = "Adventurer Pack (7)";
        player.PackButton.SubscribeToClick(data => OnFantasyCornerClick(player.Session, "Pack", data));
        player.PackButton.Visible = true;

        CreateThemedText(layer, null, "MAP · 6", -104, -22, 72, 18, 12, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.BottomRight, HudAnchor.BottomRight).Visible = true;
        CreateThemedText(layer, null, "PACK · 7", -32, -22, 72, 18, 12, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.BottomRight, HudAnchor.BottomRight).Visible = true;
    }

    // =========================================================================
    // Shared Modal Panel & Probe Layer (layer override, explicit legacy, contrast)
    // =========================================================================
    private void BuildModalPanel(PlayerState player, HudLayer layer)
    {
        player.ModalPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 420,
            Height = 200,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ModalPanel.ZOrder = 40;
        player.ModalPanel.Visible = false;

        CreateThemedText(layer, player.ModalPanel, "Themed Modal Panel", 0, 0, 360, 28, 22, HudWeight.Bold, HudAlignment.Left).Visible = true;
        CreateThemedText(layer, player.ModalPanel, "Press Esc or click Confirm/Close to verify themed modal input.",
            0, 36, 360, 44, 15, HudWeight.Normal, HudAlignment.Left).Visible = true;

        HudStack actions = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = 0,
            OffsetY = 0,
            Width = 320,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        actions.Parent = player.ModalPanel;
        actions.Orientation = HudStackOrientation.Horizontal;
        actions.Spacing = 12f;
        actions.AutoSize = true;
        actions.Visible = true;

        player.ModalCloseButton = layer.CreateButton(new HudLayout
        {
            Width = 136,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ModalCloseButton.Parent = actions;
        player.ModalCloseButton.ChildOrder = 0;
        player.ModalCloseButton.Text = "Close";
        player.ModalCloseButton.Style = HudButtonStyle.Secondary;
        player.ModalCloseButton.SubscribeToClick(data => OnModalButtonClick(player.Session, "Close", data));
        player.ModalCloseButton.Visible = true;

        player.ModalConfirmButton = layer.CreateButton(new HudLayout
        {
            Width = 152,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ModalConfirmButton.Parent = actions;
        player.ModalConfirmButton.ChildOrder = 1;
        player.ModalConfirmButton.Text = "Confirm";
        player.ModalConfirmButton.Style = HudButtonStyle.Primary;
        player.ModalConfirmButton.SubscribeToClick(data => OnModalButtonClick(player.Session, "Confirm", data));
        player.ModalConfirmButton.Visible = true;
    }

    private void BuildOverrideProbeLayer(PlayerState player)
    {
        if (player.OverrideLayer != null)
        {
            player.OverrideLayer.Dispose();
            player.OverrideLayer = null;
        }
        player.OverrideLayer = player.Agent.Client.UI.Hud.CreateLayer("themes-probe");

        player.ProbePanel = player.OverrideLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 28,
            OffsetY = 0,
            Width = 340,
            Height = 196,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ProbePanel.Visible = player.ProbeVisible;

        player.ProbeTitle = CreateThemedText(player.OverrideLayer, player.ProbePanel, "Layer Theme Probe",
            0, 0, 290, 26, 18, HudWeight.Bold, HudAlignment.Left);
        player.ProbeTitle.Visible = true;

        player.ProbeStatus = CreateThemedText(player.OverrideLayer, player.ProbePanel, "Inheriting owner theme",
            0, 30, 290, 22, 14, HudWeight.Normal, HudAlignment.Left);
        player.ProbeStatus.Visible = true;

        player.ProbeProgress = player.OverrideLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 62,
            Width = 288,
            Height = 12,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ProbeProgress.Parent = player.ProbePanel;
        player.ProbeProgress.Value = 0.55f;
        player.ProbeProgress.Visible = true;

        player.ProbeButtonStack = player.OverrideLayer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 290,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ProbeButtonStack.Parent = player.ProbePanel;
        player.ProbeButtonStack.Orientation = HudStackOrientation.Horizontal;
        player.ProbeButtonStack.Spacing = 10f;
        player.ProbeButtonStack.AutoSize = true;
        player.ProbeButtonStack.Visible = true;

        player.ProbeActionButton = player.OverrideLayer.CreateButton(new HudLayout
        {
            Width = 136,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ProbeActionButton.Parent = player.ProbeButtonStack;
        player.ProbeActionButton.ChildOrder = 0;
        player.ProbeActionButton.Text = "Probe";
        player.ProbeActionButton.Style = HudButtonStyle.Primary;
        player.ProbeActionButton.SubscribeToClick(data => OnProbeClick(player.Session, data));
        player.ProbeActionButton.Visible = true;

        player.ProbeCancelButton = player.OverrideLayer.CreateButton(new HudLayout
        {
            Width = 136,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ProbeCancelButton.Parent = player.ProbeButtonStack;
        player.ProbeCancelButton.ChildOrder = 1;
        player.ProbeCancelButton.Text = "Cancel";
        player.ProbeCancelButton.Style = HudButtonStyle.Quiet;
        player.ProbeCancelButton.SubscribeToClick(data => OnProbeClick(player.Session, data));
        player.ProbeCancelButton.Visible = true;
    }

    private void RebuildPlayerMain(PlayerState player)
    {
        if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
        if (player.MainLayer != null)
        {
            player.MainLayer.Dispose();
            player.MainLayer = null;
        }
        player.RestartButton = null;
        player.LeaveRaceButton = null;
        player.LapNumberText = null;
        player.BaitSlot = null;
        player.TackleBoxButton = null;
        player.CastButton = null;
        player.FishCaughtValue = null;
        player.TalkButton = null;
        for (int i = 0; i < 5; ++i) player.AbilitySlots[i] = null;
        player.MapButton = null;
        player.PackButton = null;
        player.ModalPanel = null;
        player.ModalConfirmButton = null;
        player.ModalCloseButton = null;
        player.ModalOpen = false;

        player.MainLayer = player.Agent.Client.UI.Hud.CreateLayer("themes-private-" + currentMode);
        if (currentMode == ModeRacing) BuildRacingPrivate(player, player.MainLayer);
        else if (currentMode == ModeCozy) BuildCozyPrivate(player, player.MainLayer);
        else BuildFantasyPrivate(player, player.MainLayer);

        BuildModalPanel(player, player.MainLayer);
        player.DismissSub = player.MainLayer.SubscribeToDismissed(data => OnDismissed(player.Session, data));
    }

    private void AddPlayer(AgentPrivate agent)
    {
        if (agent == null || !agent.IsValid) return;
        SessionId session = agent.AgentInfo.SessionId;
        if (players.ContainsKey(session)) return;

        var player = new PlayerState { Session = session, Agent = agent };
        players[session] = player;
        try
        {
            RebuildPlayerMain(player);
            BuildOverrideProbeLayer(player);
            player.TriggerCmdSub = agent.Client.SubscribeToCommand("Trigger", CommandAction.Pressed, (CommandData data) =>
            {
                ++worldCmdCounter;
                Log.Write(LogLevel.Info, "HudThemesDemo", "WORLD_CMD#" + worldCmdCounter + " session=" + session + " cmd=Trigger");
            }, (CancelData cancel) => { });
            player.Action1CmdSub = agent.Client.SubscribeToCommand("Action1", CommandAction.Pressed, (CommandData data) =>
            {
                ++worldCmdCounter;
                Log.Write(LogLevel.Info, "HudThemesDemo", "WORLD_CMD#" + worldCmdCounter + " session=" + session + " cmd=Action1");
            }, (CancelData cancel) => { });
            Log.Write(LogLevel.Info, "HudThemesDemo", "JOINED session=" + session + " mode=" + currentMode + " theme=" + currentOwnerThemeName + " players=" + players.Count);
        }
        catch
        {
            RemovePlayer(session, true);
            throw;
        }
    }

    private void RemovePlayer(SessionId session, bool disposeLayers)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player)) return;
        players.Remove(session);
        if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
        if (player.TriggerCmdSub != null) { player.TriggerCmdSub.Unsubscribe(); player.TriggerCmdSub = null; }
        if (player.Action1CmdSub != null) { player.Action1CmdSub.Unsubscribe(); player.Action1CmdSub = null; }
        if (disposeLayers)
        {
            if (player.MainLayer != null) { player.MainLayer.Dispose(); player.MainLayer = null; }
            if (player.OverrideLayer != null) { player.OverrideLayer.Dispose(); player.OverrideLayer = null; }
            if (player.FutureLayer != null) { player.FutureLayer.Dispose(); player.FutureLayer = null; }
        }
        Log.Write(LogLevel.Info, "HudThemesDemo", "REMOVED session=" + session + " remainingPlayers=" + players.Count);
    }

    // =========================================================================
    // Click & Dismiss Handlers
    // =========================================================================
    private void OnRacingRestartClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        ++player.RestartCount;
        if (player.LapNumberText != null) player.LapNumberText.Text = "Restarts: " + player.RestartCount;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=Restart session=" + session + " count=" + player.RestartCount +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnRacingLeaveClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=LeaveRace session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnCozyBaitClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        if (player.BaitCount > 0) --player.BaitCount;
        if (player.BaitSlot != null) player.BaitSlot.Badge = "x" + player.BaitCount;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=BaitSlot session=" + session + " bait=" + player.BaitCount +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnCozyTackleClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        if (player.CastButton != null) player.CastButton.Enabled = !player.CastButton.Enabled;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=TackleBox session=" + session + " castEnabled=" + (player.CastButton != null && player.CastButton.Enabled) +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnCozyCastClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        ++player.FishCaught;
        if (player.FishCaughtValue != null) player.FishCaughtValue.Text = "Session catches: " + player.FishCaught;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=Cast session=" + session + " caught=" + player.FishCaught +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnFantasyTalkClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=Talk session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnFantasySlotClick(SessionId session, int index, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        if (index == 1 && player.AbilitySlots[1] != null)
        {
            player.AbilitySlots[1].Cooldown(3.0, HudTimeFormat.SecondsCeil);
        }
        else if (index == 4 && player.AbilitySlots[4] != null && player.PotionCount > 0)
        {
            --player.PotionCount;
            player.AbilitySlots[4].Badge = player.PotionCount.ToString();
        }
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=Slot" + (index + 1) + " session=" + session + " potions=" + player.PotionCount +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnFantasyCornerClick(SessionId session, string name, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=" + name + " session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnModalButtonClick(SessionId session, string name, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        SetModalOpen(player, false);
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=Modal" + name + " session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnProbeClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player)) return;
        ++clickCounter;
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "CLICK#" + clickCounter + " button=Probe session=" + session +
            " source=" + data.Source + " shortcut=" + data.Shortcut + " seq=" + data.Sequence);
    }

    private void OnDismissed(SessionId session, HudDismissedData data)
    {
        if (data.SessionId != session) return;
        ++dismissCounter;
        PlayerState player;
        if (players.TryGetValue(session, out player))
        {
            SetModalOpen(player, false);
        }
        Log.Write(LogLevel.Info, "HudThemesDemo",
            "DISMISSED#" + dismissCounter + " session=" + session + " layer=" + data.LayerId +
            " reason=" + data.Reason + " panel=" + data.PanelId + " modalReq=" + data.ModalRequest + " seq=" + data.Sequence);
    }

    private static void SetModalOpen(PlayerState player, bool open)
    {
        if (player.ModalPanel == null) return;
        player.ModalOpen = open;
        player.ModalPanel.Visible = open;
        if (open) player.ModalPanel.RequestFocus();
    }

    // =========================================================================
    // Chat Control Hooks for Deterministic Live Qualification
    // =========================================================================
    private void OnChatMessage(ChatData data)
    {
        PlayerState player;
        if (!players.TryGetValue(data.SourceId, out player)) return;
        string msg = (data.Message ?? "").Trim();

        if (msg == "/mode racing") { SwitchMode(ModeRacing); return; }
        if (msg == "/mode cozy") { SwitchMode(ModeCozy); return; }
        if (msg == "/mode fantasy") { SwitchMode(ModeFantasy); return; }

        if (msg.StartsWith("/owner "))
        {
            ApplyOwnerTheme(msg.Substring(7));
            return;
        }
        if (msg == "/probe on")
        {
            player.ProbeVisible = true;
            if (player.ProbePanel != null) player.ProbePanel.Visible = true;
            Log.Write(LogLevel.Info, "HudThemesDemo", "PROBE visible=true session=" + player.Session);
            return;
        }
        if (msg == "/probe off")
        {
            player.ProbeVisible = false;
            if (player.ProbePanel != null) player.ProbePanel.Visible = false;
            Log.Write(LogLevel.Info, "HudThemesDemo", "PROBE visible=false session=" + player.Session);
            return;
        }
        if (msg.StartsWith("/override "))
        {
            string arg = msg.Substring(10).Trim().ToLowerInvariant();
            if (player.OverrideLayer == null) return;
            player.ProbeVisible = true;
            if (player.ProbePanel != null) player.ProbePanel.Visible = true;
            if (arg == "clear")
            {
                player.OverrideLayer.ClearTheme();
                if (player.ProbeStatus != null) player.ProbeStatus.Text = "Inheriting owner theme";
                Log.Write(LogLevel.Info, "HudThemesDemo", "LAYER_OVERRIDE cleared session=" + player.Session);
            }
            else
            {
                string canonical;
                HudTheme t = ThemeByName(arg, out canonical);
                player.OverrideLayer.SetTheme(t);
                if (player.ProbeStatus != null) player.ProbeStatus.Text = "Layer override: " + canonical;
                Log.Write(LogLevel.Info, "HudThemesDemo", "LAYER_OVERRIDE theme=" + canonical + " session=" + player.Session);
            }
            return;
        }
        if (msg == "/explicit on")
        {
            if (player.ProbePanel != null)
            {
                player.ProbeVisible = true;
                player.ProbePanel.Visible = true;
                player.ProbePanel.Background = LinearRgb(0x16384C, 0.94f);
                player.ProbePanel.BorderColor = LinearRgb(0xFFD24C, 1f);
            }
            if (player.ProbeTitle != null) player.ProbeTitle.Color = LinearRgb(0xFFF4C2, 1f);
            if (player.ProbeProgress != null) player.ProbeProgress.FillColor = LinearRgb(0xFF7B3B, 1f);
            if (player.ProbeStatus != null) player.ProbeStatus.Text = "Explicit legacy colours active";
            Log.Write(LogLevel.Info, "HudThemesDemo", "EXPLICIT_STYLE on session=" + player.Session);
            return;
        }
        if (msg == "/inherit")
        {
            if (player.ProbePanel != null) player.ProbePanel.InheritTheme();
            if (player.ProbeTitle != null) player.ProbeTitle.InheritTheme();
            if (player.ProbeProgress != null) player.ProbeProgress.InheritTheme();
            if (player.ProbeStatus != null) player.ProbeStatus.Text = "Inherited theme restored";
            Log.Write(LogLevel.Info, "HudThemesDemo", "EXPLICIT_STYLE inherited session=" + player.Session);
            return;
        }
        if (msg == "/contrast on")
        {
            if (player.OverrideLayer == null) return;
            player.ProbeVisible = true;
            if (player.ProbePanel != null) player.ProbePanel.Visible = true;
            // Deliberately low-contrast theme: near-black foreground/border/accent on near-black surface.
            // Client WCAG contrast correction lifts readable colours and emits ContrastCorrected diagnostic.
            HudTheme lowContrast = new HudTheme
            {
                Surface = LinearRgb(0x101218, 0.96f),
                Border = LinearRgb(0x161820, 1f),
                Foreground = LinearRgb(0x1A1C24, 1f),
                Accent = LinearRgb(0x1E2028, 1f),
                Caution = LinearRgb(0x281414, 1f),
                Font = HudThemeFont.Rounded,
                TypeScale = 1f,
                Radius = 10f,
                Spacing = 8f,
                Shape = HudShape.Rounded,
                BorderTreatment = HudBorderTreatment.Plain,
                Elevation = HudElevation.Soft,
            };
            player.OverrideLayer.SetTheme(lowContrast);
            if (player.ProbeStatus != null) player.ProbeStatus.Text = "Low-contrast theme (corrected)";
            Log.Write(LogLevel.Info, "HudThemesDemo", "CONTRAST_PROBE enabled session=" + player.Session);
            return;
        }
        if (msg == "/contrast off")
        {
            if (player.OverrideLayer != null) player.OverrideLayer.ClearTheme();
            if (player.ProbeStatus != null) player.ProbeStatus.Text = "Inheriting owner theme";
            Log.Write(LogLevel.Info, "HudThemesDemo", "CONTRAST_PROBE cleared session=" + player.Session);
            return;
        }
        if (msg == "/vr-sizing-probe")
        {
            if (player.FutureLayer != null) player.FutureLayer.Dispose();
            player.FutureLayer = player.Agent.Client.UI.Hud.CreateLayer("vr-sizing-probe");
            var sizingTheme = HudTheme.Cozy; sizingTheme.TypeScale = 2f; sizingTheme.Spacing = 16f;
            player.FutureLayer.SetTheme(sizingTheme);
            var probe = player.FutureLayer.CreateButton(new HudLayout
            {
                Anchor = HudAnchor.Center, Pivot = HudAnchor.Center, Width = 320, Height = 80,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            probe.Text = "VR sizing probe"; probe.Icon = "shop"; probe.Visible = true;
            probe.Cooldown(60, HudTimeFormat.SecondsCeil);
            Log.Write(LogLevel.Info, "HudThemesDemo", "VR_SIZING_PROBE created themed cooldown button session=" + player.Session);
            return;
        }
        if (msg == "/future-layer")
        {
            if (player.FutureLayer != null) { player.FutureLayer.Dispose(); player.FutureLayer = null; }
            player.FutureLayer = player.Agent.Client.UI.Hud.CreateLayer("themes-future");
            HudPanel p = player.FutureLayer.CreatePanel(new HudLayout
            {
                Anchor = HudAnchor.TopLeft,
                Pivot = HudAnchor.TopLeft,
                OffsetX = 28,
                OffsetY = 176,
                Width = 240,
                Height = 64,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            p.Visible = true;
            CreateThemedText(player.FutureLayer, p, "Future layer inherits owner", 0, 0, 200, 26, 14, HudWeight.Bold, HudAlignment.Left).Visible = true;
            Log.Write(LogLevel.Info, "HudThemesDemo", "FUTURE_LAYER created session=" + player.Session + " ownerTheme=" + currentOwnerThemeName);
            return;
        }
        if (msg == "/cooldown" || msg.StartsWith("/cooldown "))
        {
            string arg = msg.Length > 10 ? msg.Substring(10).Trim().ToLowerInvariant() : "";
            HudButton target = (currentMode == ModeFantasy && player.AbilitySlots[1] != null)
                ? player.AbilitySlots[1]
                : (player.RestartButton != null ? player.RestartButton : player.TackleBoxButton);
            if (target == null) return;
            if (arg == "clear")
            {
                target.ClearCooldown();
                Log.Write(LogLevel.Info, "HudThemesDemo", "COOLDOWN cleared session=" + player.Session);
            }
            else
            {
                double sec;
                if (TryParseInvariantDouble(arg, out sec)
                    && !double.IsNaN(sec) && !double.IsInfinity(sec)
                    && sec >= 0.0 && sec <= 3600.0)
                {
                    target.Cooldown(sec, HudTimeFormat.SecondsCeil);
                    Log.Write(LogLevel.Info, "HudThemesDemo",
                        "COOLDOWN started seconds=" + sec + " session=" + player.Session);
                }
                else
                {
                    if (player.Agent != null)
                    {
                        player.Agent.SendChat("Invalid /cooldown value. Use 'clear' or a finite number between 0 and 3600 seconds.");
                    }
                    Log.Write(LogLevel.Info, "HudThemesDemo",
                        "COOLDOWN rejected arg=" + arg + " session=" + player.Session);
                }
            }
            return;
        }
        if (msg == "/digits 1")
        {
            if (raceTimeText != null) raceTimeText.Text = "1:11.111";
            if (speedText != null) speedText.Text = "111";
            Log.Write(LogLevel.Info, "HudThemesDemo", "DIGITS variant=1");
            return;
        }
        if (msg == "/digits 8")
        {
            if (raceTimeText != null) raceTimeText.Text = "8:88.888";
            if (speedText != null) speedText.Text = "888";
            Log.Write(LogLevel.Info, "HudThemesDemo", "DIGITS variant=8");
            return;
        }
        if (msg == "/modal on") { SetModalOpen(player, true); Log.Write(LogLevel.Info, "HudThemesDemo", "MODAL open=true session=" + player.Session); return; }
        if (msg == "/modal off") { SetModalOpen(player, false); Log.Write(LogLevel.Info, "HudThemesDemo", "MODAL open=false session=" + player.Session); return; }
        if (msg == "/dispose")
        {
            RemovePlayer(player.Session, true);
            Log.Write(LogLevel.Info, "HudThemesDemo", "DISPOSED session=" + data.SourceId);
            return;
        }
    }

    // =========================================================================
    // Helpers (preserve theme inheritance: never write Color unless explicit!)
    // =========================================================================
    // Sansar's script Enforcer disallows System.Globalization.CultureInfo and System.IFormatProvider,
    // so parse ASCII decimal numbers with '.' directly for culture-independent validation.
    private static bool TryParseInvariantDouble(string text, out double value)
    {
        value = 0.0;
        if (string.IsNullOrEmpty(text)) return false;
        int i = 0;
        int len = text.Length;
        bool negative = false;
        if (text[i] == '+' || text[i] == '-')
        {
            negative = (text[i] == '-');
            ++i;
        }
        bool hasDigit = false;
        double result = 0.0;
        while (i < len && text[i] >= '0' && text[i] <= '9')
        {
            hasDigit = true;
            result = result * 10.0 + (text[i] - '0');
            ++i;
        }
        if (i < len && text[i] == '.')
        {
            ++i;
            double place = 0.1;
            while (i < len && text[i] >= '0' && text[i] <= '9')
            {
                hasDigit = true;
                result += (text[i] - '0') * place;
                place *= 0.1;
                ++i;
            }
        }
        if (!hasDigit) return false;
        if (i < len && (text[i] == 'e' || text[i] == 'E'))
        {
            ++i;
            bool expNeg = false;
            if (i < len && (text[i] == '+' || text[i] == '-'))
            {
                expNeg = (text[i] == '-');
                ++i;
            }
            bool hasExpDigit = false;
            int exp = 0;
            while (i < len && text[i] >= '0' && text[i] <= '9')
            {
                hasExpDigit = true;
                if (exp < 1000) exp = exp * 10 + (text[i] - '0');
                ++i;
            }
            if (!hasExpDigit) return false;
            result *= Math.Pow(10.0, expNeg ? -exp : exp);
        }
        if (i != len) return false;
        if (double.IsNaN(result) || double.IsInfinity(result)) return false;
        value = negative ? -result : result;
        return true;
    }

    private static HudText CreateThemedText(HudLayer layer, IHudContainer parent, string text,
        float x, float y, float w, float h, float fontSize, HudWeight weight, HudAlignment alignment,
        HudAnchor anchor = HudAnchor.TopLeft, HudAnchor pivot = HudAnchor.TopLeft)
    {
        HudText el = layer.CreateText(new HudLayout
        {
            Anchor = anchor,
            Pivot = pivot,
            OffsetX = x,
            OffsetY = y,
            Width = w,
            Height = h,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        if (parent != null) el.Parent = parent;
        el.Text = text;
        el.FontSize = fontSize;
        el.Weight = weight;
        el.Alignment = alignment;
        return el;
    }

    private static void AddCozyRule(HudLayer layer, HudPanel parent, float y, float width)
    {
        HudPanel rule = layer.CreatePanel();
        rule.Padding = 0f;
        rule.CornerRadius = 0f;
        rule.BorderWidth = 1f;
        rule.Background = new Color(0f, 0f, 0f, 0f);
        rule.Layout = new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = y,
            Width = width,
            Height = 1,
            SafeArea = HudSafeArea.PlatformSafe,
        };
        rule.Parent = parent;
        rule.Visible = true;
    }

    private static void AddFantasyRule(HudLayer layer, HudPanel parent, float y, float width)
    {
        HudPanel rule = layer.CreatePanel();
        rule.Padding = 0f;
        rule.CornerRadius = 0f;
        rule.BorderWidth = 1f;
        rule.Background = new Color(0f, 0f, 0f, 0f);
        rule.Layout = new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = y,
            Width = width,
            Height = 1,
            SafeArea = HudSafeArea.PlatformSafe,
        };
        rule.Parent = parent;
        rule.Visible = true;
    }
}
