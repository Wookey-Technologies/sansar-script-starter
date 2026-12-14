/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>M4a controls exit demo built strictly from public Sansar.Simulation HUD APIs
/// and the ScriptLibrary.Hud InventoryGrid / ForEveryPlayer kits.</summary>
/// <remarks>Exercises:
/// (a) Concept 10 in Native and Fantasy with <see cref="InventoryGrid.SetScrolling(bool, int)"/>
///     using 40 items scrolling inside the fixed 5x5 viewport, plus a 76-item (>64) mode proving
///     bounded 64-cell windows and paging;
/// (b) Concept 09 overflowing vertical Game Menu and horizontal Action Row inside Scroll containers
///     without wrapping;
/// (c) Labelled stepped ("Music volume", 0..100 step 5) and continuous ("Look sensitivity", 0..1)
///     Sliders with per-player Change/Commit counters and committed-value echo text.</remarks>
public class HudControlsDemo : SceneObjectScript
{
    private const string ModeControls = "controls";
    private const string ModeInvNative = "inv-native";
    private const string ModeInvFantasy = "inv-fantasy";
    private const string ModeInvLarge = "inv-large";
    private const string ModeInvLargeFantasy = "inv-large-fantasy";

    private const int SliceInset = 28;

    /// <summary>Optional M3b Fantasy gold double-rule nine-slice frame (insets 28/28/28/28).</summary>
    public TextureResource NineSliceFrame;

    /// <summary>Optional M3b Fantasy item icons (blade, lantern, potion, shield, prism, scroll).</summary>
    [MinEntries(0)]
    [MaxEntries(16)]
    public List<TextureResource> ItemIcons;

    private static readonly string[] ModeNames = new[] { "Play", "Build", "Photo" };
    private static readonly string[] ModeIcons = new[] { "play", "box", "photo" };
    private static readonly string[] PaletteIcons = new[] { "grid", "target", "eye", "settings" };
    private static readonly string[] PaletteTips = new[] { "Snap grid", "Target mode", "Preview", "Preferences" };

    private static readonly string[] MenuLabels = new[]
    {
        "Resume", "Shop", "Game settings", "Audio", "Controls", "Inventory", "Codex", "Leave game"
    };
    private static readonly string[] MenuIcons = new[]
    {
        "play", "shop", "settings", "eye", "grid", "box", "photo", "leave"
    };

    private static readonly string[] ActionLabels = new[]
    {
        "Place", "Paint", "Move", "Rotate", "Remove", "Scale", "Clone", "Inspect"
    };
    private static readonly string[] ActionIcons = new[]
    {
        "box", "brush", "hand", "rotate", "remove", "grid", "target", "eye"
    };
    private static readonly HudShortcut[] ActionShortcuts = new[]
    {
        HudShortcut.Action1, HudShortcut.Action2, HudShortcut.Action3, HudShortcut.Action4, HudShortcut.Action5,
        HudShortcut.None, HudShortcut.None, HudShortcut.None
    };

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal AgentPrivate Agent;
        internal HudLayer Layer;
        internal IEventSubscription DismissSub;
        internal readonly List<IEventSubscription> Subs = new List<IEventSubscription>();

        // Concept 09 + Settings Sliders
        internal HudPanel ModePanel;
        internal HudStack ModeStack;
        internal HudStack PaletteStack;
        internal HudText MenuHeader;
        internal HudScroll MenuScroll;
        internal HudStack MenuStack;
        internal HudScroll ActionScroll;
        internal HudStack ActionStack;
        internal HudPanel SettingsPanel;
        internal HudSlider MusicSlider;
        internal HudText MusicEcho;
        internal HudSlider SensSlider;
        internal HudText SensEcho;
        internal HudText StatusText;

        internal int MusicChanges;
        internal int MusicCommits;
        internal float MusicCommitted = 50f;
        internal int SensChanges;
        internal int SensCommits;
        internal float SensCommitted = 0.50f;
        internal int ModeIndex = 1;
        internal int PaletteIndex = 0;

        // Concept 10 Scrolling InventoryGrid (40 items or >64 items)
        internal InventoryGrid Inventory;
        internal readonly List<InventoryItem> Items = new List<InventoryItem>();
        internal int Coins = 112;
        internal int Gems = 3;
        internal bool Disposed;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private ForEveryPlayer perPlayer;
    private HudLayer broadcastLayer;
    private HudText broadcastText;
    private HudProgress broadcastBar;

    private string activeMode = ModeControls;
    private float sharedMusicVolume = 50f;
    private float sharedSensitivity = 0.50f;
    private int totalSliderChanges;
    private int totalSliderCommits;
    private int totalClicks;

    public override void Init()
    {
        BuildBroadcastLayer();
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        perPlayer = new ForEveryPlayer(ScenePrivate, "m4a-controls", OnPlayerReady);
        Log.Write(LogLevel.Info, "HudControlsDemo",
            "Initialized M4a controls demo hasNineSlice=" + (NineSliceFrame != null) +
            " itemIcons=" + (ItemIcons != null ? ItemIcons.Count : 0));
    }

    private void BuildBroadcastLayer()
    {
        broadcastLayer = ScenePrivate.Hud.CreateLayer("m4a-controls-status");
        broadcastText = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 18,
            Width = 360,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastText.FontSize = 15;
        broadcastText.Weight = HudWeight.Bold;
        broadcastText.Color = Color.White;
        broadcastText.Visible = true;

        broadcastBar = broadcastLayer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 46,
            Width = 220,
            Height = 8,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastBar.FillColor = new Color(0.129f, 0.737f, 0.812f, 1.0f);
        broadcastBar.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        broadcastBar.Visible = true;
        UpdateBroadcastBanner();
    }

    private void UpdateBroadcastBanner()
    {
        if (broadcastText != null)
        {
            broadcastText.Text = string.Format("M4a Controls [{0}] · Music {1:0}%", activeMode, sharedMusicVolume);
        }
        if (broadcastBar != null)
        {
            broadcastBar.Value = Clamp01(sharedMusicVolume / 100f);
        }
    }

    private void OnPlayerReady(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var player = new PlayerState
        {
            Session = session,
            Agent = agent,
            Layer = layer,
            MusicCommitted = sharedMusicVolume,
            SensCommitted = sharedSensitivity,
        };
        player.DismissSub = layer.SubscribeToDismissed(data =>
        {
            Log.Write(LogLevel.Info, "HudControlsDemo",
                "DISMISSED session=" + data.SessionId + " reason=" + data.Reason + " seq=" + data.Sequence);
        });
        players[session] = player;
        BuildModeForPlayer(player, activeMode);
        Log.Write(LogLevel.Info, "HudControlsDemo",
            "PLAYER_READY session=" + session + " mode=" + activeMode +
            " music=" + sharedMusicVolume.ToString("0.##") +
            " sens=" + sharedSensitivity.ToString("0.###"));
    }

    private void OnUserRemoved(UserData data)
    {
        PlayerState player;
        if (players.TryGetValue(data.User, out player))
        {
            DisposePlayerContent(player);
            if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
            players.Remove(data.User);
        }
    }

    private void DisposePlayerContent(PlayerState player)
    {
        foreach (IEventSubscription sub in player.Subs)
        {
            if (sub != null) sub.Unsubscribe();
        }
        player.Subs.Clear();
        if (player.Inventory != null)
        {
            player.Inventory.Dispose();
            player.Inventory = null;
        }
        RemoveIfAlive(player.ModePanel); player.ModePanel = null; player.ModeStack = null;
        RemoveIfAlive(player.PaletteStack); player.PaletteStack = null;
        RemoveIfAlive(player.MenuHeader); player.MenuHeader = null;
        RemoveIfAlive(player.MenuScroll); player.MenuScroll = null; player.MenuStack = null;
        RemoveIfAlive(player.ActionScroll); player.ActionScroll = null; player.ActionStack = null;
        RemoveIfAlive(player.SettingsPanel); player.SettingsPanel = null;
        player.MusicSlider = null; player.MusicEcho = null;
        player.SensSlider = null; player.SensEcho = null;
        player.StatusText = null;
    }

    private static void RemoveIfAlive(HudText el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudPanel el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudStack el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudScroll el) { if (el != null) { try { el.Remove(); } catch { } } }

    private void BuildModeForPlayer(PlayerState player, string mode)
    {
        if (player.Disposed || player.Layer == null) return;
        DisposePlayerContent(player);

        if (mode == ModeInvNative)
        {
            player.Layer.SetTheme(HudTheme.Native);
            BuildInventoryMode(player, false, 40);
        }
        else if (mode == ModeInvFantasy)
        {
            player.Layer.SetTheme(HudTheme.Fantasy);
            BuildInventoryMode(player, true, 40);
        }
        else if (mode == ModeInvLarge)
        {
            player.Layer.SetTheme(HudTheme.Native);
            BuildInventoryMode(player, false, 76);
        }
        else if (mode == ModeInvLargeFantasy)
        {
            player.Layer.SetTheme(HudTheme.Fantasy);
            BuildInventoryMode(player, true, 76);
        }
        else
        {
            player.Layer.SetTheme(HudTheme.Native);
            BuildControlsMode(player);
        }
    }

    private void BuildControlsMode(PlayerState player)
    {
        HudLayer layer = player.Layer;
        SessionId session = player.Session;

        // 1. Concept 09 TopCenter segmented single-select Stack inside pill Panel
        player.ModePanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 64,
            Width = 372,
            Height = 68,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ModePanel.Padding = 6f;
        player.ModePanel.CornerRadius = 34f;
        player.ModePanel.Background = new Color(0.08f, 0.10f, 0.13f, 0.78f);
        player.ModePanel.BorderColor = new Color(1f, 1f, 1f, 0.45f);
        player.ModePanel.BorderWidth = 1f;
        player.ModePanel.Visible = true;

        player.ModeStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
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

        HudButton selectedModeBtn = null;
        for (int i = 0; i < ModeNames.Length; ++i)
        {
            int idx = i;
            HudButton btn = layer.CreateButton(new HudLayout { Width = 108, Height = 44, SafeArea = HudSafeArea.PlatformSafe });
            btn.Parent = player.ModeStack;
            btn.ChildOrder = i;
            btn.Text = ModeNames[i];
            btn.Icon = ModeIcons[i];
            btn.Style = HudButtonStyle.Secondary;
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                player.ModeIndex = idx;
                ++totalClicks;
                if (player.StatusText != null) player.StatusText.Text = "Last: Mode " + ModeNames[idx];
                Log.Write(LogLevel.Info, "HudControlsDemo",
                    "CLICK#" + totalClicks + " session=" + data.SessionId + " target=Mode:" + ModeNames[idx] +
                    " source=" + data.Source + " seq=" + data.Sequence);
            }));
            if (i == player.ModeIndex) selectedModeBtn = btn;
        }
        if (selectedModeBtn != null) player.ModeStack.SelectedButton = selectedModeBtn;

        // 2. Concept 09 CenterLeft vertical icon-only palette
        player.PaletteStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 24,
            OffsetY = -10,
            Width = 52,
            Height = 224,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.PaletteStack.Orientation = HudStackOrientation.Vertical;
        player.PaletteStack.Spacing = 8f;
        player.PaletteStack.AutoSize = true;
        player.PaletteStack.Visible = true;

        for (int i = 0; i < PaletteIcons.Length; ++i)
        {
            int idx = i;
            HudButton btn = layer.CreateButton(new HudLayout { Width = 48, Height = 48, SafeArea = HudSafeArea.PlatformSafe });
            btn.Parent = player.PaletteStack;
            btn.ChildOrder = i;
            btn.Text = "";
            btn.Icon = PaletteIcons[i];
            btn.Tooltip = PaletteTips[i];
            btn.Style = HudButtonStyle.Secondary;
            btn.Selected = (i == player.PaletteIndex);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                player.PaletteIndex = idx;
                ++totalClicks;
                if (player.StatusText != null) player.StatusText.Text = "Last: Palette " + PaletteIcons[idx];
                Log.Write(LogLevel.Info, "HudControlsDemo",
                    "CLICK#" + totalClicks + " session=" + data.SessionId + " target=Palette:" + PaletteIcons[idx] +
                    " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 3. Concept 09 CenterRight overflowing vertical GAME MENU inside Scroll (no wrap)
        HudText menuHdr = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -48,
            OffsetY = -142,
            Width = 264,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        menuHdr.Text = "GAME MENU";
        menuHdr.FontSize = 14;
        menuHdr.Weight = HudWeight.Bold;
        menuHdr.Color = new Color(0.88f, 0.92f, 0.96f, 0.92f);
        menuHdr.Visible = true;
        player.MenuHeader = menuHdr;

        player.MenuScroll = layer.CreateScroll(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -48,
            OffsetY = -6,
            Width = 264,
            Height = 232,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MenuScroll.Axis = HudAxis.Vertical;
        player.MenuScroll.Padding = 0f;
        player.MenuScroll.Visible = true;

        player.MenuStack = layer.CreateStack(new HudLayout
        {
            Width = 240,
            Height = 454,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MenuStack.Parent = player.MenuScroll;
        player.MenuStack.Orientation = HudStackOrientation.Vertical;
        player.MenuStack.Spacing = 10f;
        player.MenuStack.AutoSize = true;
        player.MenuStack.Visible = true;

        for (int i = 0; i < MenuLabels.Length; ++i)
        {
            string label = MenuLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout { Width = 240, Height = 48, SafeArea = HudSafeArea.PlatformSafe });
            btn.Parent = player.MenuStack;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Icon = MenuIcons[i];
            btn.Style = (i == 0) ? HudButtonStyle.Primary
                : (i == MenuLabels.Length - 1) ? HudButtonStyle.Caution
                : HudButtonStyle.Secondary;
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++totalClicks;
                if (player.StatusText != null) player.StatusText.Text = "Last: Menu " + label;
                Log.Write(LogLevel.Info, "HudControlsDemo",
                    "CLICK#" + totalClicks + " session=" + data.SessionId + " target=Menu:" + label +
                    " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 4. Concept 09 BottomCenter overflowing horizontal Action Row inside Scroll (no wrap)
        player.ActionScroll = layer.CreateScroll(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -20,
            Width = 560,
            Height = 76,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ActionScroll.Axis = HudAxis.Horizontal;
        player.ActionScroll.Padding = 0f;
        player.ActionScroll.Visible = true;

        player.ActionStack = layer.CreateStack(new HudLayout
        {
            Width = 1280,
            Height = 52,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ActionStack.Parent = player.ActionScroll;
        player.ActionStack.Orientation = HudStackOrientation.Horizontal;
        player.ActionStack.Spacing = 8f;
        player.ActionStack.AutoSize = true;
        player.ActionStack.Visible = true;

        for (int i = 0; i < ActionLabels.Length; ++i)
        {
            string label = ActionLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout { Width = 152, Height = 52, SafeArea = HudSafeArea.PlatformSafe });
            btn.Parent = player.ActionStack;
            btn.ChildOrder = i;
            btn.AutoSize = true;
            btn.MinWidth = 136f;
            btn.Text = label;
            btn.Icon = ActionIcons[i];
            btn.Style = (i == 0) ? HudButtonStyle.Primary : HudButtonStyle.Secondary;
            if (ActionShortcuts[i] != HudShortcut.None) btn.Shortcut = ActionShortcuts[i];
            if (i == 4) btn.Enabled = false; // Concept 09 "Remove" disabled button
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++totalClicks;
                if (player.StatusText != null) player.StatusText.Text = "Last: Action " + label;
                Log.Write(LogLevel.Info, "HudControlsDemo",
                    "CLICK#" + totalClicks + " session=" + data.SessionId + " target=Action:" + label +
                    " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 5. Labelled settings Sliders beside the Concept 09 controls
        player.SettingsPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = -90,
            OffsetY = -10,
            Width = 380,
            Height = 268,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SettingsPanel.Padding = 18f;
        player.SettingsPanel.CornerRadius = 12f;
        player.SettingsPanel.Visible = true;

        HudText settingsHdr = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 344,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        settingsHdr.Parent = player.SettingsPanel;
        settingsHdr.Text = "SETTINGS";
        settingsHdr.FontSize = 15;
        settingsHdr.Weight = HudWeight.Bold;
        settingsHdr.Visible = true;

        // Stepped Slider: "Music volume", 0..100 step 5
        player.MusicSlider = layer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 30,
            Width = 344,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MusicSlider.Parent = player.SettingsPanel;
        player.MusicSlider.Axis = HudAxis.Horizontal;
        player.MusicSlider.SetRange(0f, 100f, 5f);
        player.MusicSlider.Value = player.MusicCommitted;
        player.MusicSlider.Text = "Music volume";
        player.MusicSlider.Tooltip = "Adjust music volume (0..100, step 5)";
        player.MusicSlider.Visible = true;

        player.MusicEcho = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 90,
            Width = 344,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MusicEcho.Parent = player.SettingsPanel;
        player.MusicEcho.FontSize = 14;
        player.MusicEcho.Visible = true;

        // Continuous Slider: "Look sensitivity", 0..1 continuous (step 0)
        player.SensSlider = layer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 120,
            Width = 344,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SensSlider.Parent = player.SettingsPanel;
        player.SensSlider.Axis = HudAxis.Horizontal;
        player.SensSlider.SetRange(0f, 1f, 0f);
        player.SensSlider.Value = player.SensCommitted;
        player.SensSlider.Text = "Look sensitivity";
        player.SensSlider.Tooltip = "Adjust continuous look sensitivity (0..1)";
        player.SensSlider.Visible = true;

        player.SensEcho = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 180,
            Width = 344,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SensEcho.Parent = player.SettingsPanel;
        player.SensEcho.FontSize = 14;
        player.SensEcho.Visible = true;

        player.StatusText = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 208,
            Width = 344,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.StatusText.Parent = player.SettingsPanel;
        player.StatusText.FontSize = 13;
        player.StatusText.Text = "Last: ready";
        player.StatusText.Visible = true;

        UpdateSliderEchoes(player);

        player.Subs.Add(player.MusicSlider.SubscribeToValueChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            if (data.IsFinal)
            {
                ++player.MusicCommits;
                ++totalSliderCommits;
                player.MusicCommitted = data.Value;
                sharedMusicVolume = data.Value;
                player.MusicSlider.Value = data.Value;
                UpdateBroadcastBanner();
                if (player.StatusText != null)
                {
                    player.StatusText.Text = string.Format(
                        "Last: Music={0:0}% (s={1}, {2})", data.Value, data.SessionId, data.Source);
                }
            }
            else
            {
                ++player.MusicChanges;
                ++totalSliderChanges;
            }
            UpdateSliderEchoes(player);
            Log.Write(LogLevel.Info, "HudControlsDemo",
                string.Format(
                    "SLIDER_VALUE slider=Music session={0} agent={1} phase={2} value={3:0.###} gesture={4} rev={5} seq={6} source={7} chg={8} com={9}",
                    data.SessionId, data.AgentId, data.IsFinal ? "Commit" : "Change", data.Value,
                    data.GestureId, data.InputRevision, data.Sequence, data.Source,
                    player.MusicChanges, player.MusicCommits));
        }));

        player.Subs.Add(player.SensSlider.SubscribeToValueChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            if (data.IsFinal)
            {
                ++player.SensCommits;
                ++totalSliderCommits;
                player.SensCommitted = data.Value;
                sharedSensitivity = data.Value;
                player.SensSlider.Value = data.Value;
                if (player.StatusText != null)
                {
                    player.StatusText.Text = string.Format(
                        "Last: Sens={0:0.00} (s={1}, {2})", data.Value, data.SessionId, data.Source);
                }
            }
            else
            {
                ++player.SensChanges;
                ++totalSliderChanges;
            }
            UpdateSliderEchoes(player);
            Log.Write(LogLevel.Info, "HudControlsDemo",
                string.Format(
                    "SLIDER_VALUE slider=Sensitivity session={0} agent={1} phase={2} value={3:0.####} gesture={4} rev={5} seq={6} source={7} chg={8} com={9}",
                    data.SessionId, data.AgentId, data.IsFinal ? "Commit" : "Change", data.Value,
                    data.GestureId, data.InputRevision, data.Sequence, data.Source,
                    player.SensChanges, player.SensCommits));
        }));
    }

    private void UpdateSliderEchoes(PlayerState player)
    {
        if (player.MusicEcho != null)
        {
            player.MusicEcho.Text = string.Format(
                "Music: {0:0}% (chg:{1} com:{2})", player.MusicCommitted, player.MusicChanges, player.MusicCommits);
        }
        if (player.SensEcho != null)
        {
            player.SensEcho.Text = string.Format(
                "Sens: {0:0.00} (chg:{1} com:{2})", player.SensCommitted, player.SensChanges, player.SensCommits);
        }
    }

    private void BuildInventoryMode(PlayerState player, bool fantasy, int itemCount)
    {
        SeedInventoryItems(player.Items, itemCount, fantasy);
        player.Inventory = new InventoryGrid(player.Layer, new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = 0,
            Width = 880,
            Height = 672,
            SafeArea = HudSafeArea.PlatformSafe,
        }, columns: 5, rows: 5);

        if (fantasy && NineSliceFrame != null)
        {
            player.Inventory.Panel.SetBackground(NineSliceFrame, SliceInset, SliceInset, SliceInset, SliceInset);
        }

        player.Inventory.SetScrolling(true, 64);
        player.Inventory.SetItems(player.Items);
        UpdateInventoryFooter(player);

        SessionId session = player.Session;
        player.Inventory.Selected += (item, data) =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++totalClicks;
            Log.Write(LogLevel.Info, "HudControlsDemo",
                "INV_SELECTED session=" + data.SessionId + " item=" + item.Id + " name=" + item.Name +
                " page=" + (player.Inventory.Page + 1) + "/" + player.Inventory.PageCount +
                " source=" + data.Source + " seq=" + data.Sequence);
        };
        player.Inventory.UseRequested += (item, data) =>
        {
            if (data.SessionId != session || player.Disposed) return;
            for (int i = 0; i < player.Items.Count; ++i)
            {
                if (player.Items[i].Id == item.Id)
                {
                    if (item.Count > 1)
                    {
                        player.Items[i] = new InventoryItem(item.Id, item.Name, item.Icon, item.Count - 1,
                            item.RarityColor, item.Description, item.RarityPips, item.Category, item.Image);
                    }
                    else
                    {
                        player.Items.RemoveAt(i);
                    }
                    break;
                }
            }
            player.Inventory.SetItems(player.Items);
            UpdateInventoryFooter(player);
            Log.Write(LogLevel.Info, "HudControlsDemo",
                "INV_USE session=" + data.SessionId + " item=" + item.Id + " remaining=" + player.Items.Count + " seq=" + data.Sequence);
        };
        player.Inventory.DropRequested += (item, data) =>
        {
            if (data.SessionId != session || player.Disposed) return;
            player.Items.RemoveAll(x => x.Id == item.Id);
            player.Inventory.SetItems(player.Items);
            UpdateInventoryFooter(player);
            Log.Write(LogLevel.Info, "HudControlsDemo",
                "INV_DROP session=" + data.SessionId + " item=" + item.Id + " remaining=" + player.Items.Count + " seq=" + data.Sequence);
        };
        player.Inventory.Closed += () =>
        {
            Log.Write(LogLevel.Info, "HudControlsDemo", "INV_CLOSED session=" + session);
        };
        player.Inventory.Show(true);
    }

    private void UpdateInventoryFooter(PlayerState player)
    {
        if (player.Inventory == null) return;
        float used = Math.Min(50f, player.Items.Count * 0.78f);
        player.Inventory.SetFooter(
            string.Format("{0} coins     {1} gems", player.Coins, player.Gems),
            used, 50f);
    }

    private void SeedInventoryItems(List<InventoryItem> dst, int count, bool useFantasyArt)
    {
        dst.Clear();
        Color common = new Color(0.55f, 0.60f, 0.65f, 1.0f);
        Color uncommon = new Color(0.42f, 0.80f, 0.36f, 1.0f);
        Color rare = new Color(0.32f, 0.64f, 1.0f, 1.0f);
        Color epic = new Color(0.72f, 0.48f, 1.0f, 1.0f);
        Color legendary = new Color(1.0f, 0.77f, 0.22f, 1.0f);

        Color[] rarityColors = new[] { common, uncommon, rare, epic, legendary };
        string[] baseNames = new[]
        {
            "Starforged Blade", "Surveyor Pick", "Aegis Buckler", "Healing Tonic", "Clear Water Flask",
            "Wisp Lantern", "Sunfire Prism", "Vault Key", "Trail Boots", "Orchard Apple",
            "Runestone Shard", "Gale Feather", "Wayfarer Coin", "Canyon Map", "Ember Wisp",
            "Silverleaf Herb", "River Perch", "Chronicle Seal", "Grapple Hook", "Compass Dial"
        };
        string[] baseIcons = new[]
        {
            "target", "build", "box", "brush", "play",
            "eye", "photo", "settings", "leave", "shop",
            "grid", "rotate", "hand", "box", "target",
            "brush", "play", "photo", "hand", "rotate"
        };
        string[] categories = new[] { "Gear", "Supplies", "Quest" };
        int[] basePips = new[] { 3, 2, 1, 1, 0, 3, 4, 2, 0, 0, 1, 0, 0, 1, 2, 0, 1, 4, 2, 1 };
        int[] baseCounts = new[] { 1, 1, 1, 6, 12, 1, 2, 1, 3, 9, 24, 40, 1, 1, 5, 18, 4, 1, 1, 1 };

        for (int i = 0; i < count; ++i)
        {
            int idx = i % baseNames.Length;
            int tier = i / baseNames.Length;
            string id = string.Format("item-{0:00}", i + 1);
            string name = tier == 0 ? baseNames[idx] : (baseNames[idx] + " +" + tier);
            int pips = basePips[idx];
            int stack = baseCounts[idx];
            string cat = categories[i % categories.Length];
            TextureResource art = (useFantasyArt && ItemIcons != null && ItemIcons.Count > 0)
                ? ItemIcons[i % ItemIcons.Count]
                : null;
            string desc = (i == 5)
                ? "Reveals hidden paths while held.\nBurns one ember wisp every minute.\nLight radius     12 m\nWeight           1.5\nValue            80 coins"
                : string.Format(
                    "Expedition slot #{0} ({1}).\nWeight           {2:0.0}\nValue            {3} coins",
                    i + 1, cat, 0.5f + (i % 5) * 0.4f, 15 + (i + 1) * 10);
            dst.Add(new InventoryItem(id, name, baseIcons[idx], stack, rarityColors[pips], desc, pips, cat, art));
        }
    }

    private void OnChatMessage(ChatData data)
    {
        if (string.IsNullOrEmpty(data.Message)) return;
        string msg = data.Message.Trim();
        if (msg.StartsWith("/mode ", StringComparison.OrdinalIgnoreCase))
        {
            string requested = msg.Substring(6).Trim().ToLowerInvariant();
            if (requested == ModeControls || requested == ModeInvNative || requested == ModeInvFantasy ||
                requested == ModeInvLarge || requested == ModeInvLargeFantasy)
            {
                activeMode = requested;
                UpdateBroadcastBanner();
                foreach (var kv in players) BuildModeForPlayer(kv.Value, activeMode);
                Log.Write(LogLevel.Info, "HudControlsDemo", "MODE_SWITCH mode=" + activeMode + " by=" + data.SourceId);
            }
            return;
        }
        if (msg.StartsWith("/slider-set ", StringComparison.OrdinalIgnoreCase))
        {
            float val;
            if (float.TryParse(msg.Substring(12).Trim(), out val))
            {
                PlayerState player;
                if (players.TryGetValue(data.SourceId, out player) && player.MusicSlider != null)
                {
                    player.MusicSlider.Value = val;
                    player.MusicCommitted = player.MusicSlider.Value;
                    sharedMusicVolume = player.MusicCommitted;
                    UpdateSliderEchoes(player);
                    UpdateBroadcastBanner();
                    Log.Write(LogLevel.Info, "HudControlsDemo",
                        string.Format(
                            "SLIDER_SCRIPT_WRITE session={0} requested={1:0.###} canonical={2:0.###}",
                            data.SourceId, val, player.MusicSlider.Value));
                }
            }
            return;
        }
        if (msg.StartsWith("/scroll-to ", StringComparison.OrdinalIgnoreCase))
        {
            float off;
            if (float.TryParse(msg.Substring(11).Trim(), out off))
            {
                PlayerState player;
                if (players.TryGetValue(data.SourceId, out player))
                {
                    if (player.Inventory != null && player.Inventory.Scroll != null)
                        player.Inventory.Scroll.ScrollTo(off);
                    else if (player.MenuScroll != null)
                        player.MenuScroll.ScrollTo(off);
                    Log.Write(LogLevel.Info, "HudControlsDemo",
                        string.Format("SCROLL_TO session={0} offset={1:0.##}", data.SourceId, off));
                }
            }
            return;
        }
        if (msg.Equals("/dispose", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var kv in players)
            {
                kv.Value.Disposed = true;
                DisposePlayerContent(kv.Value);
                if (kv.Value.DismissSub != null) { kv.Value.DismissSub.Unsubscribe(); kv.Value.DismissSub = null; }
            }
            if (perPlayer != null) { perPlayer.Dispose(); perPlayer = null; }
            if (broadcastLayer != null) { try { broadcastLayer.Dispose(); } catch (InvalidOperationException) { } broadcastLayer = null; }
            Log.Write(LogLevel.Info, "HudControlsDemo",
                "DISPOSED totalChanges=" + totalSliderChanges + " totalCommits=" + totalSliderCommits + " totalClicks=" + totalClicks);
        }
    }

    private static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
}
