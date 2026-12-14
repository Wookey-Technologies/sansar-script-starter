/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>Reflective event contract used by <see cref="HudImagesForeignDonor"/> to pass its
/// own <see cref="TextureResource"/> handle to <see cref="HudImagesDemo"/> so live M3b tests can
/// prove foreign-script handle refusal (<see cref="InvalidOperationException"/>).</summary>
public interface IHudForeignTextureEvent
{
    TextureResource ForeignTexture { get; }
}

/// <summary>Reflective payload carrying a second script's <see cref="TextureResource"/> handle.</summary>
public sealed class HudForeignTextureEvent : Reflective, IHudForeignTextureEvent
{
    public HudForeignTextureEvent(TextureResource texture)
    {
        ForeignTexture = texture;
    }

    public TextureResource ForeignTexture { get; }
}

/// <summary>Companion donor script attached beside <see cref="HudImagesDemo"/> to provide a
/// genuine foreign-owner <see cref="TextureResource"/> parameter handle over script events.</summary>
public class HudImagesForeignDonor : SceneObjectScript
{
    /// <summary>Texture parameter owned by this separate script instance.</summary>
    public TextureResource ForeignTexture;

    public override void Init()
    {
        SubscribeToScriptEvent("hud.images.request_foreign", data => ShareHandle("request"));
        Timer.Create(TimeSpan.FromMilliseconds(250), () => ShareHandle("init"));
        Log.Write(LogLevel.Info, "HudImagesForeignDonor",
            "Initialized donor hasTexture=" + (ForeignTexture != null ? "true" : "false"));
    }

    private void ShareHandle(string trigger)
    {
        if (ForeignTexture == null) return;
        PostScriptEvent("hud.images.foreign_handle", new HudForeignTextureEvent(ForeignTexture));
        Log.Write(LogLevel.Info, "HudImagesForeignDonor",
            "DONOR_SHARED trigger=" + trigger + " resource=" + ForeignTexture.ResourceId);
    }
}

/// <summary>M3b creator-images live exit demo built strictly from public Sansar.Simulation HUD APIs
/// and the ScriptLibrary.Hud InventoryGrid kit.</summary>
/// <remarks>Completes Concept 02 Fantasy with a circular portrait (<see cref="PortraitTexture"/>),
/// shows nine-slice Panel and Button art (<see cref="NineSliceFrame"/>, insets 28/28/28/28) at
/// multiple sizes, maps <see cref="ItemIcons"/> onto ability slots and an item preview strip,
/// builds Concept 10 Fantasy from the <see cref="InventoryGrid"/> kit alongside a
/// <see cref="HudTheme.Native"/> sibling layer, and provides chat commands (<c>/foreign</c>,
/// <c>/cube</c>, <c>/clear</c>, <c>/bad-insets</c>, <c>/restore</c>) to exercise authority
/// refusal and fallback behaviour live.</remarks>
public class HudImagesDemo : SceneObjectScript
{
    private const string ModeFantasy = "fantasy";
    private const string ModeInventory = "inventory";

    private const int SliceLeft = 28;
    private const int SliceTop = 28;
    private const int SliceRight = 28;
    private const int SliceBottom = 28;

    /// <summary>Circular alpha-cropped Fantasy portrait for Concept 02.</summary>
    public TextureResource PortraitTexture;

    /// <summary>Fantasy gold double-rule nine-slice frame (insets 28/28/28/28) for Panels and Buttons.</summary>
    public TextureResource NineSliceFrame;

    /// <summary>Negative cubemap texture fixture used by /cube to trigger unsupported_dimension fallback.</summary>
    public TextureResource CubeTexture;

    /// <summary>Fantasy item icons (blade, lantern, potion, shield, prism, scroll) for ability slots and preview.</summary>
    [MinEntries(0)]
    [MaxEntries(16)]
    public List<TextureResource> ItemIcons;

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal AgentPrivate Agent;
        internal HudLayer MainLayer;
        internal HudLayer NativeSiblingLayer;
        internal IEventSubscription DismissSub;
        internal IEventSubscription TriggerCmdSub;

        // Concept 02 Fantasy private elements
        internal HudButton TalkButton;
        internal HudPanel ShowcasePanel;
        internal HudButton ShowcaseSmallButton;
        internal HudButton ShowcaseWideButton;
        internal HudPanel AbilityPanel;
        internal HudButton[] AbilitySlots = new HudButton[5];
        internal HudButton MapButton;
        internal HudButton PackButton;
        internal int PotionCount = 3;
        internal int TalkClicks;

        // Concept 10 Fantasy InventoryGrid + Native sibling layer
        internal InventoryGrid Inventory;
        internal HudPanel IconPreviewPanel;
        internal HudButton[] PreviewSlots = new HudButton[6];
        internal HudPanel NativeSiblingPanel;
        internal HudText NativeSiblingLabel;
        internal HudButton NativeSiblingButton;
        internal IEventSubscription NativeSiblingSub;
        internal int NativeSiblingPings;

        // Per-player authoritative inventory state (SF1: player-local mutations & footer)
        internal readonly List<InventoryItem> Items = new List<InventoryItem>();
        internal int Coins = 112;
        internal int Gems = 3;

        // Dedicated VR passive <-> interactive surface transition probe layer
        internal HudLayer VrProbeLayer;
        internal HudPanel VrProbePanel;
        internal HudImage VrProbePortrait;
        internal HudText VrProbeLabel;
        internal HudButton VrProbeButton;
        internal IEventSubscription VrProbeButtonSub;
        internal int VrProbeClicks;

        // Dedicated non-zero-origin Grid cell clip probe layer (/clip-probe on|off)
        internal HudLayer ClipProbeLayer;

        internal bool InventoryUseNineSlice;
        internal bool Disposed;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private HudLayer broadcastLayer;
    private HudImage broadcastPortrait;
    private HudPanel broadcastQuestPanel;
    private HudText broadcastStatusText;
    private TextureResource receivedForeignTexture;
    private string currentMode = ModeFantasy;
    private string artStateLabel = "normal";
    private int clickCounter;
    private int selectedCounter;
    private int useCounter;
    private int dropCounter;
    private int dismissCounter;
    private int foreignRefusedCounter;
    private int worldCmdCounter;

    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, data => AddPlayer(ScenePrivate.FindAgent(data.User)));
        ScenePrivate.User.Subscribe(User.RemoveUser, data => RemovePlayer(data.User));
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        SubscribeToScriptEvent("hud.images.foreign_handle", OnForeignTextureEvent);

        ScenePrivate.Hud.SetTheme(HudTheme.Fantasy);
        RebuildBroadcast();
        foreach (AgentPrivate agent in ScenePrivate.GetAgents())
        {
            AddPlayer(agent);
        }
        PostScriptEvent("hud.images.request_foreign", new HudForeignTextureEvent(null));
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "Initialized M3b images demo mode=" + currentMode
            + " portrait=" + (PortraitTexture != null ? PortraitTexture.ResourceId.ToString() : "null")
            + " nineSlice=" + (NineSliceFrame != null ? NineSliceFrame.ResourceId.ToString() : "null")
            + " cube=" + (CubeTexture != null ? CubeTexture.ResourceId.ToString() : "null")
            + " itemIcons=" + (ItemIcons != null ? ItemIcons.Count : 0));
    }

    private void OnForeignTextureEvent(ScriptEventData data)
    {
        if (data == null || data.Data == null) return;
        IHudForeignTextureEvent payload = data.Data.AsInterface<IHudForeignTextureEvent>();
        if (payload == null || payload.ForeignTexture == null) return;
        receivedForeignTexture = payload.ForeignTexture;
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "FOREIGN_RECEIVED resource=" + receivedForeignTexture.ResourceId);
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

    private TextureResource GetItemIcon(int index)
    {
        if (ItemIcons == null || index < 0 || index >= ItemIcons.Count) return null;
        return ItemIcons[index];
    }

    private static HudText CreateThemedText(
        HudLayer layer, IHudContainer parent, string text,
        float x, float y, float w, float h, float fontSize,
        HudWeight weight, HudAlignment align,
        HudAnchor anchor = HudAnchor.TopLeft, HudAnchor pivot = HudAnchor.TopLeft)
    {
        HudText t = layer.CreateText(new HudLayout
        {
            Anchor = anchor,
            Pivot = pivot,
            OffsetX = x,
            OffsetY = y,
            Width = w,
            Height = h,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        if (parent != null) t.Parent = parent;
        t.Text = text;
        t.FontSize = fontSize;
        t.Weight = weight;
        t.Alignment = align;
        t.InheritTheme();
        return t;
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

    private void SwitchMode(string mode)
    {
        string key = (mode ?? "").Trim().ToLowerInvariant();
        if (key != ModeFantasy && key != ModeInventory) return;
        currentMode = key;
        artStateLabel = "normal";
        ScenePrivate.Hud.SetTheme(HudTheme.Fantasy);
        RebuildBroadcast();
        foreach (PlayerState player in players.Values)
        {
            RebuildPlayer(player);
        }
        Log.Write(LogLevel.Info, "HudImagesDemo", "MODE_SWITCH mode=" + currentMode + " players=" + players.Count);
    }

    private void RebuildBroadcast()
    {
        broadcastPortrait = null;
        broadcastQuestPanel = null;
        broadcastStatusText = null;
        if (broadcastLayer != null)
        {
            try { broadcastLayer.Dispose(); } catch (InvalidOperationException) { }
            broadcastLayer = null;
        }
        broadcastLayer = ScenePrivate.Hud.CreateLayer("images-broadcast-" + currentMode);
        if (currentMode == ModeFantasy) BuildFantasyBroadcast(broadcastLayer);
        else BuildInventoryBroadcast(broadcastLayer);
    }

    // =========================================================================
    // Concept 02 Complete — Fantasy Adventure with Portrait & Nine-Slice Art
    // =========================================================================
    private void BuildFantasyBroadcast(HudLayer layer)
    {
        // TopLeft circular character portrait (authorized TextureResource + built-in fallback)
        broadcastPortrait = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 26,
            Width = 88,
            Height = 88,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastPortrait.Icon = "photo";
        if (PortraitTexture != null)
        {
            broadcastPortrait.SetImage(PortraitTexture);
        }
        broadcastPortrait.Visible = true;

        // Character name + HP / MP bars aligned beside the 88px portrait
        CreateThemedText(layer, null, "Wren Ashdown", 126, 28, 280, 30, 22, HudWeight.Bold, HudAlignment.Left,
            HudAnchor.TopLeft, HudAnchor.TopLeft).Visible = true;

        HudImage hpIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 126,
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
            OffsetX = 152,
            OffsetY = 67,
            Width = 280,
            Height = 16,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        hpBar.Value = 164f / 220f;
        hpBar.FillColor = LinearRgb(0xC2412E, 1f);
        hpBar.Visible = true;

        CreateThemedText(layer, null, "164 / 220", 342, 66, 86, 18, 12, HudWeight.Bold, HudAlignment.Right,
            HudAnchor.TopLeft, HudAnchor.TopLeft).Visible = true;

        HudImage mpIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 126,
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
            OffsetX = 152,
            OffsetY = 93,
            Width = 224,
            Height = 16,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        mpBar.Value = 72f / 120f;
        mpBar.FillColor = LinearRgb(0x4C7FCC, 1f);
        mpBar.Visible = true;

        CreateThemedText(layer, null, "72 / 120", 286, 92, 86, 18, 12, HudWeight.Bold, HudAlignment.Right,
            HudAnchor.TopLeft, HudAnchor.TopLeft).Visible = true;

        // TopRight Quest Tracker Panel with nine-slice Fantasy frame (large Panel size: 400x264)
        broadcastQuestPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = -32,
            OffsetY = 28,
            Width = 400,
            Height = 264,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        if (NineSliceFrame != null)
        {
            broadcastQuestPanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        broadcastQuestPanel.Visible = true;

        HudText activeLabel = CreateThemedText(layer, broadcastQuestPanel, "ACTIVE QUEST", 0, 0, 220, 20, 12, HudWeight.Bold, HudAlignment.Left);
        activeLabel.Color = LinearRgb(0xD9B36A, 1f);
        activeLabel.Visible = true;

        HudImage scrollIcon = layer.CreateImage(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 0,
            Width = 22,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        scrollIcon.Parent = broadcastQuestPanel;
        scrollIcon.Icon = "build";
        if (GetItemIcon(5) != null) scrollIcon.SetImage(GetItemIcon(5));
        scrollIcon.Visible = true;

        CreateThemedText(layer, broadcastQuestPanel, "The Lantern Road", 0, 22, 350, 30, 23, HudWeight.Bold, HudAlignment.Left).Visible = true;
        AddFantasyRule(layer, broadcastQuestPanel, 58, 360);

        HudText obj1 = CreateThemedText(layer, broadcastQuestPanel, "[x]  Speak with the caravan master", 0, 68, 360, 22, 15, HudWeight.Normal, HudAlignment.Left);
        obj1.Opacity = 0.72f;
        obj1.Visible = true;

        CreateThemedText(layer, broadcastQuestPanel, "[ ]  Gather ember wisps", 0, 98, 280, 22, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        HudText objCount = CreateThemedText(layer, broadcastQuestPanel, "3 / 5", 290, 98, 70, 22, 16, HudWeight.Bold, HudAlignment.Right);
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
        wispBar.Parent = broadcastQuestPanel;
        wispBar.Value = 0.60f;
        wispBar.Visible = true;

        CreateThemedText(layer, broadcastQuestPanel, "[ ]  Cross the rope bridge to the watch hut", 0, 146, 360, 22, 16, HudWeight.Normal, HudAlignment.Left).Visible = true;
        AddFantasyRule(layer, broadcastQuestPanel, 182, 360);
        HudText reward = CreateThemedText(layer, broadcastQuestPanel, "Reward    120 coins  ·  Ember charm", 0, 192, 360, 22, 14, HudWeight.Bold, HudAlignment.Left);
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

        broadcastStatusText = CreateThemedText(layer, null, "LEVEL 12 · 4,310 / 10,000 XP",
            0, -16, 480, 20, 12, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.BottomCenter, HudAnchor.BottomCenter);
        broadcastStatusText.Visible = true;
    }

    private void BuildFantasyPrivate(PlayerState player, HudLayer layer)
    {
        // Contextual TALK button with nine-slice Button background (medium size: 188x56)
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
        if (NineSliceFrame != null)
        {
            player.TalkButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        player.TalkButton.SubscribeToClick(data => OnFantasyTalkClick(player.Session, data));
        player.TalkButton.Visible = true;

        // Multi-size Nine-Slice Panel + Button showcase (TopLeft below portrait)
        // Compact Panel (268x162) containing a small Button (96x44) and a wide Button (232x56),
        // all sharing NineSliceFrame (28,28,28,28) to prove dedup and corner scaling at several sizes.
        player.ShowcasePanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 136,
            Width = 268,
            Height = 212,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        if (NineSliceFrame != null)
        {
            player.ShowcasePanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        player.ShowcasePanel.Visible = true;

        CreateThemedText(layer, player.ShowcasePanel, "NINE-SLICE SIZES", 0, 0, 220, 18, 12, HudWeight.Bold, HudAlignment.Left).Visible = true;

        player.ShowcaseSmallButton = layer.CreateButton(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 24,
            Width = 148,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ShowcaseSmallButton.Parent = player.ShowcasePanel;
        player.ShowcaseSmallButton.Text = "Cast";
        player.ShowcaseSmallButton.Icon = "play";
        player.ShowcaseSmallButton.Style = HudButtonStyle.Secondary;
        if (NineSliceFrame != null)
        {
            player.ShowcaseSmallButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        player.ShowcaseSmallButton.SubscribeToClick(data => OnShowcaseClick(player.Session, "SmallNineSlice", data));
        player.ShowcaseSmallButton.Visible = true;

        player.ShowcaseWideButton = layer.CreateButton(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 104,
            Width = 232,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ShowcaseWideButton.Parent = player.ShowcasePanel;
        player.ShowcaseWideButton.Text = "Inspect Relic";
        player.ShowcaseWideButton.Icon = "eye";
        player.ShowcaseWideButton.Style = HudButtonStyle.Secondary;
        if (GetItemIcon(1) != null) player.ShowcaseWideButton.SetImage(GetItemIcon(1));
        if (NineSliceFrame != null)
        {
            player.ShowcaseWideButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        player.ShowcaseWideButton.SubscribeToClick(data => OnShowcaseClick(player.Session, "WideNineSlice", data));
        player.ShowcaseWideButton.Visible = true;

        // BottomCenter Ability Bar (nine-slice Panel + 5 Slot buttons using creator ItemIcons)
        player.AbilityPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -58,
            Width = 436,
            Height = 110,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        if (NineSliceFrame != null)
        {
            player.AbilityPanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        player.AbilityPanel.Visible = true;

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
        abilityStack.Parent = player.AbilityPanel;
        abilityStack.Orientation = HudStackOrientation.Horizontal;
        abilityStack.Spacing = 12f;
        abilityStack.AutoSize = true;
        abilityStack.Visible = true;

        string[] fallbackIcons = { "target", "eye", "photo", "box", "shop" };
        string[] slotTips =
        {
            "Starforged Blade (1)",
            "Wisp Lantern — cooldown demo (2)",
            "Sunfire Prism (3)",
            "Aegis Buckler — disabled (4)",
            "Healing Tonic — count badge (5)"
        };
        int[] iconIndices = { 0, 1, 4, 3, 2 };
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
            slot.Icon = fallbackIcons[i];
            TextureResource slotTex = GetItemIcon(iconIndices[i]);
            if (slotTex != null) slot.SetImage(slotTex);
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

        // BottomRight icon-only Map & Pack buttons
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
        if (GetItemIcon(5) != null) player.MapButton.SetImage(GetItemIcon(5));
        player.MapButton.Style = HudButtonStyle.Secondary;
        player.MapButton.Shortcut = HudShortcut.Action6;
        player.MapButton.Tooltip = "World Map (6)";
        player.MapButton.SubscribeToClick(data => OnShowcaseClick(player.Session, "Map", data));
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
        player.PackButton.Tooltip = "Open Concept 10 Fantasy Backpack (7)";
        player.PackButton.SubscribeToClick(data =>
        {
            OnShowcaseClick(player.Session, "Pack", data);
            SwitchMode(ModeInventory);
        });
        player.PackButton.Visible = true;

        CreateThemedText(layer, null, "MAP · 6", -104, -22, 72, 18, 12, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.BottomRight, HudAnchor.BottomRight).Visible = true;
        CreateThemedText(layer, null, "PACK · 7", -32, -22, 72, 18, 12, HudWeight.Bold, HudAlignment.Center,
            HudAnchor.BottomRight, HudAnchor.BottomRight).Visible = true;
    }

    // =========================================================================
    // Concept 10 Fantasy — InventoryGrid Kit + Native Sibling Layer
    // =========================================================================
    private void BuildInventoryBroadcast(HudLayer layer)
    {
        broadcastStatusText = CreateThemedText(layer, null,
            "CONCEPT 10 · FANTASY INVENTORY KIT + NATIVE SIBLING",
            24, 18, 560, 24, 14, HudWeight.Bold, HudAlignment.Left,
            HudAnchor.TopLeft, HudAnchor.TopLeft);
        broadcastStatusText.Visible = true;
    }

    private void BuildInventoryPrivate(PlayerState player, HudLayer layer)
    {
        // InventoryGrid kit inherits owner default HudTheme.Fantasy automatically
        player.Inventory = new InventoryGrid(layer, new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = -60,
            OffsetY = 12,
            Width = 880,
            Height = 672,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.Inventory.Selected += (item, data) => OnItemSelected(player.Session, item, data);
        player.Inventory.UseRequested += (item, data) => OnItemUseOrDrop(player.Session, item, data, false);
        player.Inventory.DropRequested += (item, data) => OnItemUseOrDrop(player.Session, item, data, true);
        player.Inventory.Closed += () => Log.Write(LogLevel.Info, "HudImagesDemo", "INVENTORY_CLOSED session=" + player.Session);

        if (player.InventoryUseNineSlice && NineSliceFrame != null)
        {
            player.Inventory.Panel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        PushInventoryToPlayer(player);
        player.Inventory.Show(true);

        // Creator ItemIcons strip beside the InventoryGrid (BottomLeft)
        player.IconPreviewPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 24,
            OffsetY = -20,
            Width = 480,
            Height = 108,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        if (NineSliceFrame != null)
        {
            player.IconPreviewPanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        }
        player.IconPreviewPanel.Visible = true;

        HudStack previewRow = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 444,
            Height = 70,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        previewRow.Parent = player.IconPreviewPanel;
        previewRow.Orientation = HudStackOrientation.Horizontal;
        previewRow.Spacing = 8f;
        previewRow.AutoSize = true;
        previewRow.Visible = true;

        string[] previewFallbacks = { "target", "eye", "brush", "box", "photo", "build" };
        string[] previewNames = { "Blade", "Lantern", "Tonic", "Shield", "Prism", "Scroll" };
        for (int i = 0; i < 6; ++i)
        {
            int idx = i;
            HudButton slot = layer.CreateButton(HudButtonVariant.Slot);
            slot.Layout = new HudLayout { Width = 48, Height = 48, SafeArea = HudSafeArea.PlatformSafe };
            slot.Parent = previewRow;
            slot.ChildOrder = i;
            slot.Icon = previewFallbacks[i];
            slot.Tooltip = previewNames[i];
            TextureResource tex = GetItemIcon(i);
            if (tex != null) slot.SetImage(tex);
            slot.SubscribeToClick(data => OnShowcaseClick(player.Session, "IconPreview_" + previewNames[idx], data));
            slot.Visible = true;
            player.PreviewSlots[i] = slot;
        }

        // Native Sibling Layer (explicit HudTheme.Native override coexisting beside Fantasy InventoryGrid)
        player.NativeSiblingLayer = player.Agent.Client.UI.Hud.CreateLayer("images-native-sibling");
        player.NativeSiblingLayer.SetTheme(HudTheme.Native);

        player.NativeSiblingPanel = player.NativeSiblingLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = -24,
            OffsetY = 20,
            Width = 280,
            Height = 148,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.NativeSiblingPanel.Visible = true;

        CreateThemedText(player.NativeSiblingLayer, player.NativeSiblingPanel, "Native Sibling Layer", 0, 0, 240, 24, 16, HudWeight.Bold, HudAlignment.Left).Visible = true;
        player.NativeSiblingLabel = CreateThemedText(player.NativeSiblingLayer, player.NativeSiblingPanel,
            "Theme: Native  ·  Pings: " + player.NativeSiblingPings, 0, 26, 240, 20, 13, HudWeight.Normal, HudAlignment.Left);
        player.NativeSiblingLabel.Visible = true;

        player.NativeSiblingButton = player.NativeSiblingLayer.CreateButton(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 116,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.NativeSiblingButton.Parent = player.NativeSiblingPanel;
        player.NativeSiblingButton.Text = "Ping";
        player.NativeSiblingButton.Style = HudButtonStyle.Primary;
        player.NativeSiblingButton.Visible = true;
        player.NativeSiblingSub = player.NativeSiblingButton.SubscribeToClick(data =>
        {
            if (data.SessionId != player.Session || player.Disposed) return;
            ++clickCounter;
            ++player.NativeSiblingPings;
            if (player.NativeSiblingLabel != null)
            {
                player.NativeSiblingLabel.Text = "Theme: Native  ·  Pings: " + player.NativeSiblingPings;
            }
            Log.Write(LogLevel.Info, "HudImagesDemo",
                "NATIVE_SIBLING_PING#" + clickCounter + " session=" + player.Session + " pings=" + player.NativeSiblingPings + " seq=" + data.Sequence);
        });
    }

    // =========================================================================
    // Player Lifecycle & Inventory Data
    // =========================================================================
    private void AddPlayer(AgentPrivate agent)
    {
        if (agent == null) return;
        SessionId session = agent.AgentInfo.SessionId;
        if (players.ContainsKey(session)) return;
        var player = new PlayerState { Session = session, Agent = agent };
        SeedInventoryItems(player.Items);
        player.TriggerCmdSub = agent.Client.SubscribeToCommand("Trigger", CommandAction.Pressed, (CommandData data) =>
        {
            ++worldCmdCounter;
            Log.Write(LogLevel.Info, "HudImagesDemo",
                "WORLD_CMD#" + worldCmdCounter + " session=" + session + " cmd=Trigger");
        }, (CancelData cancel) => { });
        players[session] = player;
        RebuildPlayer(player);
        Log.Write(LogLevel.Info, "HudImagesDemo", "Added player session=" + session + " mode=" + currentMode + " activePlayers=" + players.Count);
    }

    private void RebuildPlayer(PlayerState player)
    {
        if (player == null || player.Disposed) return;
        ClearPlayerLayers(player);
        player.MainLayer = player.Agent.Client.UI.Hud.CreateLayer("images-main-" + currentMode);
        player.DismissSub = player.MainLayer.SubscribeToDismissed(data =>
        {
            if (data.SessionId != player.Session || player.Disposed) return;
            ++dismissCounter;
            Log.Write(LogLevel.Info, "HudImagesDemo",
                "DISMISSED#" + dismissCounter + " session=" + player.Session + " layer=" + data.LayerId + " reason=" + data.Reason + " seq=" + data.Sequence);
        });
        if (currentMode == ModeFantasy) BuildFantasyPrivate(player, player.MainLayer);
        else BuildInventoryPrivate(player, player.MainLayer);
    }

    private static void ClearPlayerLayers(PlayerState player)
    {
        if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
        if (player.NativeSiblingSub != null) { player.NativeSiblingSub.Unsubscribe(); player.NativeSiblingSub = null; }
        if (player.VrProbeButtonSub != null) { player.VrProbeButtonSub.Unsubscribe(); player.VrProbeButtonSub = null; }
        if (player.Inventory != null) { player.Inventory.Dispose(); player.Inventory = null; }
        if (player.VrProbeLayer != null) { try { player.VrProbeLayer.Dispose(); } catch (InvalidOperationException) { } player.VrProbeLayer = null; }
        if (player.ClipProbeLayer != null) { try { player.ClipProbeLayer.Dispose(); } catch (InvalidOperationException) { } player.ClipProbeLayer = null; }
        if (player.NativeSiblingLayer != null) { try { player.NativeSiblingLayer.Dispose(); } catch (InvalidOperationException) { } player.NativeSiblingLayer = null; }
        if (player.MainLayer != null) { try { player.MainLayer.Dispose(); } catch (InvalidOperationException) { } player.MainLayer = null; }
        player.VrProbePanel = null;
        player.VrProbePortrait = null;
        player.VrProbeLabel = null;
        player.VrProbeButton = null;
        player.TalkButton = null;
        player.ShowcasePanel = null;
        player.ShowcaseSmallButton = null;
        player.ShowcaseWideButton = null;
        player.AbilityPanel = null;
        player.MapButton = null;
        player.PackButton = null;
        player.IconPreviewPanel = null;
        player.NativeSiblingPanel = null;
        player.NativeSiblingLabel = null;
        player.NativeSiblingButton = null;
        for (int i = 0; i < player.AbilitySlots.Length; ++i) player.AbilitySlots[i] = null;
        for (int i = 0; i < player.PreviewSlots.Length; ++i) player.PreviewSlots[i] = null;
    }

    private void RemovePlayer(SessionId session)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player)) return;
        players.Remove(session);
        DisposePlayer(player);
        Log.Write(LogLevel.Info, "HudImagesDemo", "Removed player session=" + session + " remainingPlayers=" + players.Count);
    }

    private static void DisposePlayer(PlayerState player)
    {
        if (player == null || player.Disposed) return;
        player.Disposed = true;
        if (player.TriggerCmdSub != null) { player.TriggerCmdSub.Unsubscribe(); player.TriggerCmdSub = null; }
        ClearPlayerLayers(player);
    }

    private void SeedInventoryItems(List<InventoryItem> items)
    {
        items.Clear();
        Color common = new Color(0.55f, 0.60f, 0.65f, 1.0f);
        Color uncommon = new Color(0.42f, 0.80f, 0.36f, 1.0f);
        Color rare = new Color(0.32f, 0.64f, 1.0f, 1.0f);
        Color epic = new Color(0.72f, 0.48f, 1.0f, 1.0f);
        Color legendary = new Color(1.0f, 0.77f, 0.22f, 1.0f);

        items.Add(new InventoryItem("item-01", "Starforged Blade", "target", 1, epic,
            "Balanced expedition blade.\nAttack           42\nWeight           2.4\nValue            240 coins", 3, "Gear", GetItemIcon(0)));
        items.Add(new InventoryItem("item-02", "Surveyor Pick", "build", 1, rare,
            "Reinforced prospecting pick.\nHarvest          +30%\nWeight           2.1\nValue            110 coins", 2, "Gear", GetItemIcon(0)));
        items.Add(new InventoryItem("item-03", "Aegis Buckler", "box", 1, uncommon,
            "Lightweight warded shield.\nDefense          18\nWeight           1.8\nValue            75 coins", 1, "Gear", GetItemIcon(3)));
        items.Add(new InventoryItem("item-04", "Healing Tonic", "brush", 6, uncommon,
            "Restores vitality in the field.\nRestore          45 HP\nWeight           0.4\nValue            18 coins", 1, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-05", "Clear Water Flask", "play", 12, common,
            "Fresh spring water for long treks.\nHydration        +25\nWeight           0.2\nValue            4 coins", 0, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-06", "Wisp Lantern", "eye", 1, epic,
            "Reveals hidden paths while held.\nBurns one ember wisp every minute.\n\nLight radius     12 m\nWeight           1.5\nValue            80 coins", 3, "Gear", GetItemIcon(1)));
        items.Add(new InventoryItem("item-07", "Sunfire Prism", "photo", 2, legendary,
            "Crystalline focus from the upper spire.\nCharge           Full\nWeight           0.6\nValue            500 coins", 4, "Quest", GetItemIcon(4)));
        items.Add(new InventoryItem("item-08", "Vault Key", "settings", 1, rare,
            "Opens the sealed observatory gate.\nUses             1\nWeight           0.1\nValue            Quest item", 2, "Quest", GetItemIcon(5)));
        items.Add(new InventoryItem("item-09", "Trail Boots", "leave", 3, common,
            "Sturdy woven travel boots.\nSpeed            +8%\nWeight           1.1\nValue            24 coins", 0, "Gear", GetItemIcon(3)));
        items.Add(new InventoryItem("item-10", "Orchard Apple", "shop", 9, common,
            "Crisp provisions from the market.\nStamina          +15\nWeight           0.15\nValue            3 coins", 0, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-11", "Runestone Shard", "grid", 24, uncommon,
            "Inscribed mineral fragment.\nPower            +4\nWeight           0.1\nValue            12 coins", 1, "Supplies", GetItemIcon(4)));
        items.Add(new InventoryItem("item-12", "Gale Feather", "rotate", 40, common,
            "Light quill prized by fletchers.\nWeight           0.05\nValue            2 coins", 0, "Supplies", GetItemIcon(5)));
        items.Add(new InventoryItem("item-13", "Wayfarer Coin", "hand", 1, common,
            "Old stamped brass token.\nWeight           0.1\nValue            15 coins", 0, "Quest", GetItemIcon(5)));
        items.Add(new InventoryItem("item-14", "Canyon Map", "box", 1, uncommon,
            "Annotated chart of lower ridges.\nRegion           South Basin\nWeight           0.2\nValue            35 coins", 1, "Quest", GetItemIcon(5)));
        items.Add(new InventoryItem("item-15", "Ember Wisp", "target", 5, rare,
            "Fuel for a Wisp Lantern.\nBurn time        60 s\nWeight           0.1\nValue            22 coins", 2, "Supplies", GetItemIcon(4)));
        items.Add(new InventoryItem("item-16", "Silverleaf Herb", "brush", 18, common,
            "Aromatic alpine leaf.\nAlchemy          Tier 1\nWeight           0.05\nValue            5 coins", 0, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-17", "River Perch", "play", 4, uncommon,
            "Fresh catch wrapped in reeds.\nNutrition        +30\nWeight           0.35\nValue            9 coins", 1, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-18", "Chronicle Seal", "photo", 1, legendary,
            "Royal wax seal of the archive.\nTier             Relic\nWeight           0.2\nValue            420 coins", 4, "Quest", GetItemIcon(5)));
        items.Add(new InventoryItem("item-19", "Grapple Hook", "hand", 1, rare,
            "Forged iron climbing anchor.\nReach            18 m\nWeight           1.6\nValue            95 coins", 2, "Gear", GetItemIcon(0)));
        items.Add(new InventoryItem("item-20", "Compass Dial", "rotate", 1, uncommon,
            "Points toward charted beacons.\nWeight           0.3\nValue            48 coins", 1, "Gear", GetItemIcon(5)));
        items.Add(new InventoryItem("item-21", "Signal Flare", "eye", 7, uncommon,
            "High-altitude visibility beacon.\nDuration         30 s\nWeight           0.2\nValue            14 coins", 1, "Supplies", GetItemIcon(4)));
        items.Add(new InventoryItem("item-22", "Surveyor Lens", "settings", 1, epic,
            "Multi-spectrum optic assembly.\nZoom             8x\nWeight           0.5\nValue            185 coins", 3, "Gear", GetItemIcon(1)));
        items.Add(new InventoryItem("item-23", "Field Rations", "shop", 11, common,
            "Packed dry expedition rations.\nStamina          +25\nWeight           0.2\nValue            6 coins", 0, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-24", "Beacon Core", "grid", 2, epic,
            "Resonant relay core.\nOutput           High\nWeight           1.2\nValue            260 coins", 3, "Quest", GetItemIcon(4)));
        items.Add(new InventoryItem("item-25", "Travel Cloak", "leave", 1, rare,
            "Weatherproof expedition mantle.\nWarmth           +20\nWeight           1.3\nValue            120 coins", 2, "Gear", GetItemIcon(3)));
        // Page 2 (6 items)
        items.Add(new InventoryItem("item-26", "Astral Sextant", "rotate", 1, legendary,
            "Celestial navigation instrument.\nPrecision        Max\nWeight           0.9\nValue            640 coins", 4, "Quest", GetItemIcon(5)));
        items.Add(new InventoryItem("item-27", "Copper Wire", "build", 15, common,
            "Spool of conductive wire.\nWeight           0.1\nValue            4 coins", 0, "Supplies", GetItemIcon(0)));
        items.Add(new InventoryItem("item-28", "Warding Charm", "eye", 3, rare,
            "Carved talisman against fog.\nDuration         5 min\nWeight           0.2\nValue            65 coins", 2, "Gear", GetItemIcon(4)));
        items.Add(new InventoryItem("item-29", "Archive Tablet", "box", 1, epic,
            "Etched slate from sector four.\nWeight           1.4\nValue            210 coins", 3, "Quest", GetItemIcon(5)));
        items.Add(new InventoryItem("item-30", "Bandage Roll", "brush", 8, common,
            "Clean linen field dressing.\nRestore          20 HP\nWeight           0.1\nValue            5 coins", 0, "Supplies", GetItemIcon(2)));
        items.Add(new InventoryItem("item-31", "Campfire Flint", "target", 2, uncommon,
            "Reliable striker stone.\nWeight           0.25\nValue            16 coins", 1, "Supplies", GetItemIcon(0)));
    }

    private static float ComputeTotalWeight(List<InventoryItem> items)
    {
        float w = 0.0f;
        for (int i = 0; i < items.Count; ++i)
        {
            w += 0.5f + items[i].Count * 0.1f;
        }
        return w;
    }

    private static void PushInventoryToPlayer(PlayerState player)
    {
        if (player == null || player.Disposed || player.Inventory == null) return;
        player.Inventory.SetItems(player.Items);
        player.Inventory.SetFooter(player.Coins + " coins     " + player.Gems + " gems", ComputeTotalWeight(player.Items), 50.0f);
    }

    // =========================================================================
    // Click Handlers
    // =========================================================================
    private void OnFantasyTalkClick(SessionId session, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player) || player.Disposed) return;
        ++clickCounter;
        ++player.TalkClicks;
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "CLICK#" + clickCounter + " session=" + session + " button=Talk count=" + player.TalkClicks + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnFantasySlotClick(SessionId session, int slotIndex, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player) || player.Disposed) return;
        ++clickCounter;
        if (slotIndex == 1 && player.AbilitySlots[1] != null)
        {
            player.AbilitySlots[1].Cooldown(4.0, HudTimeFormat.SecondsCeil);
        }
        else if (slotIndex == 4 && player.PotionCount > 0 && player.AbilitySlots[4] != null)
        {
            --player.PotionCount;
            player.AbilitySlots[4].Badge = player.PotionCount > 0 ? player.PotionCount.ToString() : "";
        }
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "CLICK#" + clickCounter + " session=" + session + " button=Slot" + (slotIndex + 1) + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnShowcaseClick(SessionId session, string name, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player) || player.Disposed) return;
        ++clickCounter;
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "CLICK#" + clickCounter + " session=" + session + " button=" + name + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemSelected(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player) || player.Disposed) return;
        ++selectedCounter;
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "SELECTED#" + selectedCounter + " session=" + session + " id=" + item.Id + " name=" + item.Name + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemUseOrDrop(SessionId session, InventoryItem request, HudClickData data, bool isDrop)
    {
        PlayerState player;
        if (data.SessionId != session || !players.TryGetValue(session, out player) || player.Disposed) return;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            InventoryItem cur = player.Items[i];
            if (!StringComparer.Ordinal.Equals(cur.Id, request.Id) || cur.Count < 1) continue;
            int remaining;
            if (isDrop || cur.Count == 1)
            {
                player.Items.RemoveAt(i);
                remaining = 0;
            }
            else
            {
                remaining = cur.Count - 1;
                player.Items[i] = new InventoryItem(cur.Id, cur.Name, cur.Icon, remaining,
                    cur.RarityColor, cur.Description, cur.RarityPips, cur.Category, cur.Image);
            }
            if (isDrop)
            {
                ++dropCounter;
                Log.Write(LogLevel.Info, "HudImagesDemo",
                    "DROP#" + dropCounter + " session=" + session + " id=" + cur.Id + " remaining=" + remaining + " itemCount=" + player.Items.Count + " seq=" + data.Sequence);
            }
            else
            {
                ++useCounter;
                Log.Write(LogLevel.Info, "HudImagesDemo",
                    "USE#" + useCounter + " session=" + session + " id=" + cur.Id + " remaining=" + remaining + " itemCount=" + player.Items.Count + " seq=" + data.Sequence);
            }
            PushInventoryToPlayer(player);
            return;
        }
    }

    // =========================================================================
    // Fallback & Authority Chat Commands
    // =========================================================================
    private void UpdateStatusBanner(string label)
    {
        artStateLabel = label;
        Log.Write(LogLevel.Info, "HudImagesDemo", "[art: " + artStateLabel + "]");
        if (broadcastStatusText == null) return;
        broadcastStatusText.Text = currentMode == ModeFantasy
            ? "LEVEL 12 · 4,310 / 10,000 XP"
            : "CONCEPT 10 · FANTASY INVENTORY KIT + NATIVE SIBLING";
    }

    private void ExerciseForeignHandle(PlayerState caller)
    {
        if (receivedForeignTexture == null)
        {
            PostScriptEvent("hud.images.request_foreign", new HudForeignTextureEvent(null));
            Log.Write(LogLevel.Warning, "HudImagesDemo", "FOREIGN_NOT_READY requested_donor=true");
            return;
        }

        bool imageRefused = false;
        bool bgRefused = false;
        if (broadcastPortrait != null)
        {
            try
            {
                broadcastPortrait.SetImage(receivedForeignTexture);
                Log.Write(LogLevel.Error, "HudImagesDemo", "FOREIGN_UNEXPECTED_ACCEPT target=Portrait");
            }
            catch (InvalidOperationException ex)
            {
                imageRefused = true;
                ++foreignRefusedCounter;
                Log.Write(LogLevel.Info, "HudImagesDemo",
                    "FOREIGN_REFUSED#" + foreignRefusedCounter + " target=Portrait resource=" + receivedForeignTexture.ResourceId + " msg=" + ex.Message);
            }
        }
        if (broadcastQuestPanel != null)
        {
            try
            {
                broadcastQuestPanel.SetBackground(receivedForeignTexture, SliceLeft, SliceTop, SliceRight, SliceBottom);
                Log.Write(LogLevel.Error, "HudImagesDemo", "FOREIGN_UNEXPECTED_ACCEPT target=QuestPanel");
            }
            catch (InvalidOperationException ex)
            {
                bgRefused = true;
                ++foreignRefusedCounter;
                Log.Write(LogLevel.Info, "HudImagesDemo",
                    "FOREIGN_REFUSED#" + foreignRefusedCounter + " target=QuestPanel resource=" + receivedForeignTexture.ResourceId + " msg=" + ex.Message);
            }
        }
        if (caller != null && caller.TalkButton != null)
        {
            try
            {
                caller.TalkButton.SetImage(receivedForeignTexture);
                Log.Write(LogLevel.Error, "HudImagesDemo", "FOREIGN_UNEXPECTED_ACCEPT target=TalkButton");
            }
            catch (InvalidOperationException ex)
            {
                ++foreignRefusedCounter;
                Log.Write(LogLevel.Info, "HudImagesDemo",
                    "FOREIGN_REFUSED#" + foreignRefusedCounter + " target=TalkButton resource=" + receivedForeignTexture.ResourceId + " msg=" + ex.Message);
            }
        }
        UpdateStatusBanner(imageRefused && bgRefused ? "foreign-refused" : "foreign-partial");
    }

    private void SwapCubeTexture()
    {
        if (CubeTexture == null)
        {
            Log.Write(LogLevel.Warning, "HudImagesDemo", "CUBE_NOT_CONFIGURED");
            return;
        }
        if (broadcastPortrait != null) broadcastPortrait.SetImage(CubeTexture);
        if (broadcastQuestPanel != null) broadcastQuestPanel.SetBackground(CubeTexture, 16, 16, 16, 16);
        foreach (PlayerState player in players.Values)
        {
            if (player.Disposed) continue;
            if (player.ShowcasePanel != null) player.ShowcasePanel.SetBackground(CubeTexture, 16, 16, 16, 16);
            if (player.ShowcaseWideButton != null)
            {
                player.ShowcaseWideButton.SetImage(CubeTexture);
                player.ShowcaseWideButton.SetBackground(CubeTexture, 16, 16, 16, 16);
            }
            if (player.AbilitySlots[0] != null) player.AbilitySlots[0].SetImage(CubeTexture);
        }
        UpdateStatusBanner("cube-fallback");
        Log.Write(LogLevel.Info, "HudImagesDemo", "SWAP_CUBE resource=" + CubeTexture.ResourceId);
    }

    private void SwapBadInsets()
    {
        if (NineSliceFrame == null) return;
        // 200 + 200 = 400 >= 256 decoded source size -> client rejects insets and falls back to token template
        if (broadcastQuestPanel != null) broadcastQuestPanel.SetBackground(NineSliceFrame, 200, 200, 200, 200);
        foreach (PlayerState player in players.Values)
        {
            if (player.Disposed) continue;
            if (player.ShowcasePanel != null) player.ShowcasePanel.SetBackground(NineSliceFrame, 200, 200, 200, 200);
            if (player.TalkButton != null) player.TalkButton.SetBackground(NineSliceFrame, 200, 200, 200, 200);
        }
        UpdateStatusBanner("bad-insets-fallback");
        Log.Write(LogLevel.Info, "HudImagesDemo", "SWAP_BAD_INSETS insets=200,200,200,200");
    }

    private void ClearImages()
    {
        if (broadcastPortrait != null) broadcastPortrait.ClearImage();
        if (broadcastQuestPanel != null) broadcastQuestPanel.ClearBackground();
        foreach (PlayerState player in players.Values)
        {
            if (player.Disposed) continue;
            if (player.ShowcasePanel != null) player.ShowcasePanel.ClearBackground();
            if (player.ShowcaseSmallButton != null) player.ShowcaseSmallButton.ClearBackground();
            if (player.ShowcaseWideButton != null)
            {
                player.ShowcaseWideButton.ClearImage();
                player.ShowcaseWideButton.ClearBackground();
            }
            if (player.TalkButton != null) player.TalkButton.ClearBackground();
            if (player.AbilityPanel != null) player.AbilityPanel.ClearBackground();
            if (player.AbilitySlots[0] != null) player.AbilitySlots[0].ClearImage();
        }
        UpdateStatusBanner("cleared");
        Log.Write(LogLevel.Info, "HudImagesDemo", "SWAP_CLEAR completed");
    }

    private void RestoreImages()
    {
        if (broadcastPortrait != null && PortraitTexture != null) broadcastPortrait.SetImage(PortraitTexture);
        if (broadcastQuestPanel != null && NineSliceFrame != null)
            broadcastQuestPanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
        foreach (PlayerState player in players.Values)
        {
            if (player.Disposed) continue;
            if (player.ShowcasePanel != null && NineSliceFrame != null)
                player.ShowcasePanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            if (player.ShowcaseSmallButton != null && NineSliceFrame != null)
                player.ShowcaseSmallButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            if (player.ShowcaseWideButton != null)
            {
                if (GetItemIcon(1) != null) player.ShowcaseWideButton.SetImage(GetItemIcon(1));
                if (NineSliceFrame != null)
                    player.ShowcaseWideButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            }
            if (player.TalkButton != null && NineSliceFrame != null)
                player.TalkButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            if (player.AbilityPanel != null && NineSliceFrame != null)
                player.AbilityPanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            if (player.AbilitySlots[0] != null && GetItemIcon(0) != null)
                player.AbilitySlots[0].SetImage(GetItemIcon(0));
        }
        UpdateStatusBanner("normal");
        Log.Write(LogLevel.Info, "HudImagesDemo", "SWAP_RESTORE completed");
    }

    private void EnsureVrProbeLayer(PlayerState player, bool interactive)
    {
        if (player == null || player.Disposed) return;
        if (player.VrProbeLayer == null)
        {
            player.VrProbeLayer = player.Agent.Client.UI.Hud.CreateLayer("images-vr-probe");
            player.VrProbePanel = player.VrProbeLayer.CreatePanel(new HudLayout
            {
                Anchor = HudAnchor.Center,
                Pivot = HudAnchor.Center,
                OffsetX = 0,
                OffsetY = 0,
                Width = 360,
                Height = 200,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            if (NineSliceFrame != null)
            {
                player.VrProbePanel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            }
            player.VrProbePanel.Visible = true;

            player.VrProbePortrait = player.VrProbeLayer.CreateImage(new HudLayout
            {
                Anchor = HudAnchor.TopLeft,
                Pivot = HudAnchor.TopLeft,
                OffsetX = 0,
                OffsetY = 0,
                Width = 72,
                Height = 72,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            player.VrProbePortrait.Parent = player.VrProbePanel;
            player.VrProbePortrait.Icon = "photo";
            if (PortraitTexture != null) player.VrProbePortrait.SetImage(PortraitTexture);
            player.VrProbePortrait.Visible = true;

            player.VrProbeLabel = CreateThemedText(player.VrProbeLayer, player.VrProbePanel,
                "VR Art Continuity Probe", 88, 12, 232, 48, 16, HudWeight.Bold, HudAlignment.Left);
            player.VrProbeLabel.Visible = true;
        }

        if (interactive)
        {
            if (player.VrProbeButton == null)
            {
                player.VrProbeButton = player.VrProbeLayer.CreateButton(new HudLayout
                {
                    Anchor = HudAnchor.BottomCenter,
                    Pivot = HudAnchor.BottomCenter,
                    OffsetX = 0,
                    OffsetY = 0,
                    Width = 220,
                    Height = 64,
                    SafeArea = HudSafeArea.PlatformSafe,
                });
                player.VrProbeButton.Parent = player.VrProbePanel;
                player.VrProbeButton.Text = "VR Nine-Slice";
                player.VrProbeButton.Icon = "play";
                player.VrProbeButton.Style = HudButtonStyle.Primary;
                if (NineSliceFrame != null)
                {
                    player.VrProbeButton.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
                }
                if (GetItemIcon(0) != null) player.VrProbeButton.SetImage(GetItemIcon(0));
                player.VrProbeButtonSub = player.VrProbeButton.SubscribeToClick(data =>
                {
                    if (data.SessionId != player.Session || player.Disposed) return;
                    ++clickCounter;
                    ++player.VrProbeClicks;
                    Log.Write(LogLevel.Info, "HudImagesDemo",
                        "VR_PROBE_CLICK#" + clickCounter + " session=" + player.Session + " clicks=" + player.VrProbeClicks + " source=" + data.Source + " seq=" + data.Sequence);
                });
                player.VrProbeButton.Visible = true;
            }
        }
        else
        {
            if (player.VrProbeButtonSub != null) { player.VrProbeButtonSub.Unsubscribe(); player.VrProbeButtonSub = null; }
            if (player.VrProbeButton != null) { try { player.VrProbeButton.Remove(); } catch (InvalidOperationException) { } player.VrProbeButton = null; }
        }
        Log.Write(LogLevel.Info, "HudImagesDemo",
            "VR_PROBE session=" + player.Session + " interactive=" + (interactive ? "true" : "false"));
    }

    private void ClearVrProbeLayer(PlayerState player)
    {
        if (player == null) return;
        if (player.VrProbeButtonSub != null) { player.VrProbeButtonSub.Unsubscribe(); player.VrProbeButtonSub = null; }
        if (player.VrProbeLayer != null) { try { player.VrProbeLayer.Dispose(); } catch (InvalidOperationException) { } player.VrProbeLayer = null; }
        player.VrProbePanel = null;
        player.VrProbePortrait = null;
        player.VrProbeLabel = null;
        player.VrProbeButton = null;
        Log.Write(LogLevel.Info, "HudImagesDemo", "VR_PROBE_CLEARED session=" + player.Session);
    }

    private void ToggleClipProbe(PlayerState player, bool enabled)
    {
        if (player == null || player.Disposed) return;
        if (player.ClipProbeLayer != null)
        {
            try { player.ClipProbeLayer.Dispose(); } catch (InvalidOperationException) { }
            player.ClipProbeLayer = null;
        }
        if (!enabled)
        {
            Log.Write(LogLevel.Info, "HudImagesDemo", "CLIP_PROBE off session=" + player.Session);
            return;
        }
        player.ClipProbeLayer = player.Agent.Client.UI.Hud.CreateLayer("images-clip-probe");
        HudPanel panel = player.ClipProbeLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 260,
            Height = 160,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        panel.Padding = 16f;
        panel.Visible = true;

        HudGrid grid = player.ClipProbeLayer.CreateGrid(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 24,
            Width = 200,
            Height = 88,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        grid.Parent = panel;
        grid.Columns = 2;
        grid.Gap = 12f;
        grid.Visible = true;

        CreateThemedText(player.ClipProbeLayer, panel, "GRID CLIP PROBE", 0, 0, 200, 20, 12,
            HudWeight.Bold, HudAlignment.Left).Visible = true;

        // Cell 0: shifted by (-24, -20) so its local clip rect has non-zero origin (lx=24, ly=20)
        HudButton clipped = player.ClipProbeLayer.CreateButton(new HudLayout
        {
            OffsetX = -24,
            OffsetY = -20,
            Width = 76,
            Height = 76,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        clipped.Parent = grid;
        clipped.ChildOrder = 0;
        clipped.Text = "Clipped";
        clipped.Style = HudButtonStyle.Primary;
        if (GetItemIcon(0) != null) clipped.SetImage(GetItemIcon(0));
        clipped.Visible = true;

        // Cell 1: unclipped reference cell beside it
        HudButton normal = player.ClipProbeLayer.CreateButton(new HudLayout
        {
            Width = 76,
            Height = 76,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        normal.Parent = grid;
        normal.ChildOrder = 1;
        normal.Text = "Normal";
        normal.Style = HudButtonStyle.Secondary;
        if (GetItemIcon(1) != null) normal.SetImage(GetItemIcon(1));
        normal.Visible = true;

        Log.Write(LogLevel.Info, "HudImagesDemo", "CLIP_PROBE on session=" + player.Session);
    }

    private void StaleRaceSwap()
    {
        // Trigger an in-flight load of CubeTexture then rapidly replace with Portrait/NineSlice so any late
        // completion from CubeTexture is discarded and the final state matches the latest source.
        SwapCubeTexture();
        Timer.Create(TimeSpan.FromMilliseconds(20), () =>
        {
            RestoreImages();
            Log.Write(LogLevel.Info, "HudImagesDemo", "STALE_RACE_RESTORED");
        });
    }

    private void OnChatMessage(ChatData data)
    {
        if (string.IsNullOrEmpty(data.Message)) return;
        string msg = data.Message.Trim();
        PlayerState caller;
        players.TryGetValue(data.SourceId, out caller);

        if (msg == "/mode fantasy") SwitchMode(ModeFantasy);
        else if (msg == "/mode inventory") SwitchMode(ModeInventory);
        else if (msg == "/foreign" || msg == "/swap foreign") ExerciseForeignHandle(caller);
        else if (msg == "/cube" || msg == "/swap cube") SwapCubeTexture();
        else if (msg == "/bad-insets" || msg == "/swap bad-insets") SwapBadInsets();
        else if (msg == "/clear" || msg == "/swap clear") ClearImages();
        else if (msg == "/restore" || msg == "/swap restore") RestoreImages();
        else if (msg == "/stale-race") StaleRaceSwap();
        else if (msg == "/vr-probe passive") EnsureVrProbeLayer(caller, false);
        else if (msg == "/vr-probe interactive") EnsureVrProbeLayer(caller, true);
        else if (msg == "/vr-probe clear") ClearVrProbeLayer(caller);
        else if (msg == "/clip-probe on") ToggleClipProbe(caller, true);
        else if (msg == "/clip-probe off") ToggleClipProbe(caller, false);
        else if (msg == "/inv-bg on" && caller != null && caller.Inventory != null && NineSliceFrame != null)
        {
            caller.InventoryUseNineSlice = true;
            caller.Inventory.Panel.SetBackground(NineSliceFrame, SliceLeft, SliceTop, SliceRight, SliceBottom);
            Log.Write(LogLevel.Info, "HudImagesDemo", "INV_BG on session=" + caller.Session);
        }
        else if (msg == "/inv-bg off" && caller != null && caller.Inventory != null)
        {
            caller.InventoryUseNineSlice = false;
            caller.Inventory.Panel.ClearBackground();
            Log.Write(LogLevel.Info, "HudImagesDemo", "INV_BG off session=" + caller.Session);
        }
        else if (msg == "/dispose-all")
        {
            if (broadcastLayer != null) { try { broadcastLayer.Dispose(); } catch (InvalidOperationException) { } broadcastLayer = null; }
            broadcastPortrait = null; broadcastQuestPanel = null; broadcastStatusText = null;
            var allPlayers = new List<PlayerState>(players.Values);
            players.Clear();
            foreach (PlayerState st in allPlayers) DisposePlayer(st);
            Log.Write(LogLevel.Info, "HudImagesDemo", "DISPOSED_ALL");
        }
        else if (msg == "/dispose" && caller != null)
        {
            DisposePlayer(caller);
            players.Remove(data.SourceId);
            if (players.Count == 0 && broadcastLayer != null)
            {
                try { broadcastLayer.Dispose(); } catch (InvalidOperationException) { }
                broadcastLayer = null;
                broadcastPortrait = null;
                broadcastQuestPanel = null;
                broadcastStatusText = null;
            }
            Log.Write(LogLevel.Info, "HudImagesDemo", "DISPOSED session=" + data.SourceId + " remainingPlayers=" + players.Count);
        }
    }
}
