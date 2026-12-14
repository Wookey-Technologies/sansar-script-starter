/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>M4d device-navigation, touch, and VR wrist-panel exit demo built strictly from
/// public Sansar.Simulation HUD APIs and ScriptLibrary.Hud kits.</summary>
/// <remarks>Exercises:
/// (1) Concept 09 (/mode controls, default): segmented single-select Stack, vertical icon palette,
///     vertical Game Menu, horizontal Action Row, and a labelled Settings Slider (0..100 step 5),
///     plus a compact shared broadcast poll layer for two-client isolation and late join;
/// (2) Concept 10 (/mode inventory): scrolling InventoryGrid (32 items + 8 empty slots) with
///     EnableDrag(true) and separate private Equipment layer (Head/Hand/Back BindEquipTarget)
///     for keyboard (Space/arrows/Enter), gamepad (X/D-pad/stick/A), and touch (tap/swipe/hold-drag);
/// (3) Concept 07 (/mode vr): HeadSpace team panel (Round 3 complete, Coral/Teal scores, Ready,
///     Change Team, Leave) and compact OffHand wrist panel (460x220 inside 480x240, countdown,
///     team badge, >=64 px Team/Leave targets) with runtime /wrist offhand|headspace|auto switching.
/// Chat commands: /theme native|fantasy, /mode controls|inventory|vr, /wrist offhand|headspace|auto,
/// /reset.</remarks>
public class HudDeviceNavDemo : SceneObjectScript
{
    private const string ModeControls = "controls";
    private const string ModeInventory = "inventory";
    private const string ModeVr = "vr";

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
    private static readonly string[] BroadcastChoices = new[] { "Vote Coral", "Vote Teal", "Ping" };

    private sealed class EquipSlotUi
    {
        internal string SlotId;
        internal string Title;
        internal string RuleHint;
        internal HudButton Button;
        internal HudText ItemName;
        internal InventoryItem Equipped;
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

        internal string Mode = ModeControls;
        internal bool FantasyTheme;

        // Controls mode (Concept 09 + Settings Slider)
        internal HudPanel SegPanel;
        internal HudStack SegStack;
        internal HudStack PaletteStack;
        internal HudText MenuHeader;
        internal HudStack MenuStack;
        internal HudStack ActionStack;
        internal HudPanel SliderPanel;
        internal HudSlider VolumeSlider;
        internal HudText VolumeEcho;
        internal HudText StatusText;
        internal float VolumeCommitted = 50f;
        internal int SegIndex = 1;

        // Inventory mode (Concept 10)
        internal InventoryGrid Inventory;
        internal HudPanel EquipPanel;
        internal HudText EquipStatus;
        internal readonly List<InventoryItem> Items = new List<InventoryItem>();
        internal readonly Dictionary<string, string> ItemTags = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly Dictionary<string, EquipSlotUi> EquipSlots = new Dictionary<string, EquipSlotUi>(StringComparer.Ordinal);
        internal int Coins = 112;
        internal int Gems = 3;

        // VR mode (Concept 07 HeadSpace + OffHand wrist)
        internal HudPanel VrHeadPanel;
        internal HudText VrSubtitle;
        internal HudText VrCoralScore;
        internal HudText VrTealScore;
        internal HudPanel WristPanel;
        internal HudText WristCountdown;
        internal HudText WristTeamText;
        internal HudVrPlacement WristPlacement = HudVrPlacement.OffHand;
        internal string TeamName = "Coral";
        internal int ReadyCount = 5;
        internal bool IsReady;

        internal bool Disposed;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private ForEveryPlayer perPlayer;

    // Shared broadcast layer for two-client concurrent gamepad/keyboard isolation & late join.
    private HudLayer broadcastLayer;
    private HudPanel broadcastPanel;
    private HudStack broadcastStack;
    private HudText broadcastStatus;
    private readonly List<IEventSubscription> broadcastSubs = new List<IEventSubscription>();

    private int clickSeq;
    private int selectSeq;
    private int sliderSeq;
    private int moveSeq;
    private int equipSeq;
    private int dismissSeq;

    public override void Init()
    {
        BuildSharedBroadcastLayer();
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        perPlayer = new ForEveryPlayer(ScenePrivate, "m4d-nav", OnPlayerReady);
        Log.Write(LogLevel.Info, "HudDeviceNavDemo", "Initialized M4d device navigation, touch, and VR wrist demo");
    }

    private void BuildSharedBroadcastLayer()
    {
        broadcastLayer = ScenePrivate.Hud.CreateLayer("m4d-shared-broadcast");
        broadcastLayer.SetTheme(HudTheme.Native);

        broadcastPanel = broadcastLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 18,
            OffsetY = 16,
            Width = 464,
            Height = 136,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastPanel.ChildOrder = 0;
        broadcastPanel.Padding = 10f;
        broadcastPanel.InheritTheme();
        broadcastPanel.Visible = true;

        broadcastStatus = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 340,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastStatus.Parent = broadcastPanel;
        broadcastStatus.FontSize = 14;
        broadcastStatus.Weight = HudWeight.Bold;
        broadcastStatus.Text = "Shared Broadcast Poll";
        broadcastStatus.Visible = true;

        broadcastStack = broadcastLayer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 30,
            Width = 344,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastStack.Parent = broadcastPanel;
        broadcastStack.Orientation = HudStackOrientation.Horizontal;
        broadcastStack.Spacing = 8f;
        broadcastStack.SelectionMode = HudSelectionMode.Single;
        broadcastStack.AutoSize = true;
        broadcastStack.Visible = true;

        for (int i = 0; i < BroadcastChoices.Length; ++i)
        {
            string label = BroadcastChoices[i];
            HudButton btn = broadcastLayer.CreateButton(new HudLayout
            {
                Width = i == 2 ? 96 : 156,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = broadcastStack;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Style = i == 0 ? HudButtonStyle.Primary : HudButtonStyle.Secondary;
            btn.Visible = true;
            broadcastSubs.Add(btn.SubscribeToClick(data =>
            {
                ++clickSeq;
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=broadcast target=" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        broadcastSubs.Add(broadcastStack.SubscribeToSelectionChanged(data =>
        {
            ++selectSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "SELECT_CHANGED#" + selectSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=broadcast stack=SharedPoll elem=" + data.SelectedElementId +
                " rev=" + data.SelectionRevision + " seq=" + data.Sequence);
        }));

        broadcastSubs.Add(broadcastLayer.SubscribeToDismissed(data =>
        {
            ++dismissSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "DISMISSED#" + dismissSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=broadcast reason=" + data.Reason + " seq=" + data.Sequence);
        }));
    }

    private void OnPlayerReady(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var player = new PlayerState
        {
            Session = session,
            Agent = agent,
            Layer = layer,
            Mode = ModeControls,
            FantasyTheme = false,
            VolumeCommitted = 50f,
            WristPlacement = HudVrPlacement.OffHand,
            TeamName = "Coral",
            ReadyCount = 5,
            IsReady = false,
        };
        try
        {
            layer.SetTheme(HudTheme.Native);
            player.EquipLayer = agent.Client.UI.Hud.CreateLayer("m4d-equip");
            player.EquipLayer.SetTheme(HudTheme.Native);

            player.DismissSub = layer.SubscribeToDismissed(data =>
            {
                ++dismissSeq;
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                    "DISMISSED#" + dismissSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private reason=" + data.Reason + " seq=" + data.Sequence);
            });
            player.EquipDismissSub = player.EquipLayer.SubscribeToDismissed(data =>
            {
                ++dismissSeq;
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                    "DISMISSED#" + dismissSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private_equip reason=" + data.Reason + " seq=" + data.Sequence);
            });

            players[session] = player;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "PLAYER_READY session=" + session + " mode=" + player.Mode + " theme=native");
        }
        catch (Exception ex)
        {
            CleanupPlayer(player);
            Log.Write(LogLevel.Error, "HudDeviceNavDemo",
                "PLAYER_INIT_FAILED session=" + session + " err=" + ex.Message);
        }
    }

    private void OnUserRemoved(UserData data)
    {
        PlayerState player;
        if (players.TryGetValue(data.User, out player))
        {
            players.Remove(data.User);
            CleanupPlayer(player);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo", "PLAYER_REMOVED session=" + data.User);
        }
    }

    private void CleanupPlayer(PlayerState player)
    {
        if (player == null || player.Disposed) return;
        player.Disposed = true;
        DisposeModeContent(player);
        if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
        if (player.EquipDismissSub != null) { player.EquipDismissSub.Unsubscribe(); player.EquipDismissSub = null; }
        if (player.EquipLayer != null) { try { player.EquipLayer.Dispose(); } catch { } player.EquipLayer = null; }
    }

    private void DisposeModeContent(PlayerState player)
    {
        foreach (IEventSubscription sub in player.Subs)
        {
            if (sub != null) sub.Unsubscribe();
        }
        player.Subs.Clear();

        if (player.Inventory != null)
        {
            try { player.Inventory.Dispose(); } catch { }
            player.Inventory = null;
        }
        RemoveIfAlive(player.EquipPanel); player.EquipPanel = null; player.EquipStatus = null;
        player.EquipSlots.Clear();

        RemoveIfAlive(player.SegPanel); player.SegPanel = null; player.SegStack = null;
        RemoveIfAlive(player.PaletteStack); player.PaletteStack = null;
        RemoveIfAlive(player.MenuHeader); player.MenuHeader = null;
        RemoveIfAlive(player.MenuStack); player.MenuStack = null;
        RemoveIfAlive(player.ActionStack); player.ActionStack = null;
        RemoveIfAlive(player.SliderPanel); player.SliderPanel = null;
        player.VolumeSlider = null; player.VolumeEcho = null; player.StatusText = null;

        RemoveIfAlive(player.VrHeadPanel); player.VrHeadPanel = null;
        player.VrSubtitle = null; player.VrCoralScore = null; player.VrTealScore = null;
        RemoveIfAlive(player.WristPanel); player.WristPanel = null;
        player.WristCountdown = null; player.WristTeamText = null;
    }

    private static void RemoveIfAlive(HudText el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudPanel el) { if (el != null) { try { el.Remove(); } catch { } } }
    private static void RemoveIfAlive(HudStack el) { if (el != null) { try { el.Remove(); } catch { } } }

    private void RebuildPlayerMode(PlayerState player)
    {
        if (player == null || player.Disposed || player.Layer == null) return;
        DisposeModeContent(player);
        HudTheme theme = player.FantasyTheme ? HudTheme.Fantasy : HudTheme.Native;
        player.Layer.SetTheme(theme);
        if (player.EquipLayer != null) player.EquipLayer.SetTheme(theme);

        if (player.Mode == ModeInventory)
        {
            BuildInventoryMode(player);
        }
        else if (player.Mode == ModeVr)
        {
            BuildVrConcept07Mode(player);
        }
        else
        {
            BuildControlsConcept09Mode(player);
        }
    }

    // ---- Mode 1: Concept 09 (rows/menus/icon palette/segmented selection + labelled Slider) ----
    private void BuildControlsConcept09Mode(PlayerState player)
    {
        HudLayer layer = player.Layer;
        SessionId session = player.Session;

        // 1. Segmented single-select Stack inside TopCenter pill Panel (ChildOrder 1)
        player.SegPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.TopCenter,
            Pivot = HudAnchor.TopCenter,
            OffsetX = 0,
            OffsetY = 64,
            Width = 404,
            Height = 72,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SegPanel.ChildOrder = 1;
        player.SegPanel.Padding = 6f;
        player.SegPanel.InheritTheme();
        player.SegPanel.Visible = true;

        player.SegStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            Width = 380,
            Height = 46,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SegStack.Parent = player.SegPanel;
        player.SegStack.Orientation = HudStackOrientation.Horizontal;
        player.SegStack.Spacing = 6f;
        player.SegStack.AutoSize = true;
        player.SegStack.SelectionMode = HudSelectionMode.Single;
        player.SegStack.Visible = true;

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
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                player.SegIndex = idx;
                ++clickSeq;
                SetStatus(player, "Seg: " + SegLabels[idx] + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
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
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "SELECT_CHANGED#" + selectSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private stack=SegStack elem=" + data.SelectedElementId +
                " rev=" + data.SelectionRevision + " seq=" + data.Sequence);
        }));

        // 2. Vertical icon-only palette (CenterLeft inside nav-rail inset, ChildOrder 2)
        player.PaletteStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 18,
            OffsetY = -12,
            Width = 54,
            Height = 224,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.PaletteStack.ChildOrder = 2;
        player.PaletteStack.Orientation = HudStackOrientation.Vertical;
        player.PaletteStack.Spacing = 8f;
        player.PaletteStack.AutoSize = true;
        player.PaletteStack.Visible = true;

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
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++clickSeq;
                SetStatus(player, "Palette: " + name + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Palette:" + name + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 3. Vertical Game Menu (CenterRight, ChildOrder 3)
        player.MenuHeader = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -20,
            OffsetY = -132,
            Width = 220,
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
            OffsetY = -10,
            Width = 220,
            Height = 220,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.MenuStack.ChildOrder = 3;
        player.MenuStack.Orientation = HudStackOrientation.Vertical;
        player.MenuStack.Spacing = 10f;
        player.MenuStack.CrossAlignment = HudCrossAlignment.Stretch;
        player.MenuStack.AutoSize = true;
        player.MenuStack.Visible = true;

        for (int i = 0; i < MenuLabels.Length; ++i)
        {
            string label = MenuLabels[i];
            HudButton btn = layer.CreateButton(new HudLayout
            {
                Width = 220,
                Height = 46,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            btn.Parent = player.MenuStack;
            btn.ChildOrder = i;
            btn.Text = label;
            btn.Icon = MenuIcons[i];
            btn.Style = i == 0 ? HudButtonStyle.Primary : (i == 3 ? HudButtonStyle.Caution : HudButtonStyle.Secondary);
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++clickSeq;
                SetStatus(player, "Menu: " + label + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Menu:" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }

        // 4. Labelled Settings Slider panel (BottomLeft, ChildOrder 4)
        player.SliderPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 18,
            OffsetY = -92,
            Width = 324,
            Height = 148,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.SliderPanel.ChildOrder = 4;
        player.SliderPanel.Padding = 14f;
        player.SliderPanel.InheritTheme();
        player.SliderPanel.Visible = true;

        HudText sliderTitle = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 190,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        sliderTitle.Parent = player.SliderPanel;
        sliderTitle.FontSize = 14;
        sliderTitle.Weight = HudWeight.Bold;
        sliderTitle.Text = "AUDIO SETTINGS";
        sliderTitle.Visible = true;

        player.VolumeEcho = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 0,
            Width = 84,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.VolumeEcho.Parent = player.SliderPanel;
        player.VolumeEcho.FontSize = 14;
        player.VolumeEcho.Weight = HudWeight.Bold;
        player.VolumeEcho.Alignment = HudAlignment.Right;
        player.VolumeEcho.Text = string.Format("{0:0}%", player.VolumeCommitted);
        player.VolumeEcho.Visible = true;

        player.VolumeSlider = layer.CreateSlider(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 30,
            Width = 282,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.VolumeSlider.Parent = player.SliderPanel;
        player.VolumeSlider.ChildOrder = 0;
        player.VolumeSlider.SetRange(0f, 100f, 5f);
        player.VolumeSlider.Value = player.VolumeCommitted;
        player.VolumeSlider.Text = "Music Volume";
        player.VolumeSlider.Tooltip = "Adjust Music Volume";
        player.VolumeSlider.Enabled = true;
        player.VolumeSlider.Visible = true;
        player.Subs.Add(player.VolumeSlider.SubscribeToValueChanged(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++sliderSeq;
            if (data.IsFinal)
            {
                player.VolumeCommitted = data.Value;
                player.VolumeSlider.Value = data.Value;
                if (player.VolumeEcho != null) player.VolumeEcho.Text = string.Format("{0:0}%", data.Value);
                SetStatus(player, string.Format("Volume: {0:0}% ({1})", data.Value, data.Source));
            }
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "SLIDER_VALUE#" + sliderSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " isFinal=" + data.IsFinal + " value=" + data.Value.ToString("0.##") +
                " gesture=" + data.GestureId + " rev=" + data.InputRevision +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        player.StatusText = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 82,
            Width = 282,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.StatusText.Parent = player.SliderPanel;
        player.StatusText.FontSize = 13;
        player.StatusText.Text = "Ready · Tab / D-Pad / Stick / Touch";
        player.StatusText.Visible = true;

        // 5. BottomCenter horizontal Action Row (ChildOrder 5)
        player.ActionStack = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomCenter,
            Pivot = HudAnchor.BottomCenter,
            OffsetX = 0,
            OffsetY = -20,
            Width = 710,
            Height = 48,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ActionStack.ChildOrder = 5;
        player.ActionStack.Orientation = HudStackOrientation.Horizontal;
        player.ActionStack.Spacing = 8f;
        player.ActionStack.AutoSize = true;
        player.ActionStack.Visible = true;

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
            btn.Visible = true;
            player.Subs.Add(btn.SubscribeToClick(data =>
            {
                if (data.SessionId != session || player.Disposed) return;
                ++clickSeq;
                SetStatus(player, "Action: " + label + " (" + data.Source + ")");
                Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                    "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                    " scope=private target=Action:" + label + " source=" + data.Source + " seq=" + data.Sequence);
            }));
        }
    }

    private static void SetStatus(PlayerState player, string text)
    {
        if (player != null && player.StatusText != null) player.StatusText.Text = text;
    }

    // ---- Mode 2: Concept 10 (scrolling InventoryGrid + Equipment layer for gamepad/touch/keyboard) ----
    private void BuildInventoryMode(PlayerState player)
    {
        SessionId session = player.Session;
        player.Inventory = new InventoryGrid(player.Layer, new HudLayout
        {
            Anchor = HudAnchor.CenterLeft,
            Pivot = HudAnchor.CenterLeft,
            OffsetX = 16,
            OffsetY = 0,
            Width = 880,
            Height = 672,
            SafeArea = HudSafeArea.PlatformSafe,
        }, columns: 5, rows: 5);

        player.Inventory.SetScrolling(true, 40);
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
        // Show(false) avoids modal focus trapping on Backpack so keyboard/gamepad focus can move
        // freely between Backpack cells and the separate private Equipment panel.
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
            OffsetY = 0,
            Width = 268,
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
            Width = 236,
            Height = 30,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        header.Parent = player.EquipPanel;
        header.Text = "Equipment";
        header.FontSize = 20;
        header.Weight = HudWeight.Bold;
        header.Visible = true;

        CreateEquipSlot(player, "head", "Head", "Hat only", 44, 0);
        CreateEquipSlot(player, "hand", "Hand", "Weapon/Tool", 148, 1);
        CreateEquipSlot(player, "back", "Back", "Cloak/Shield", 252, 2);

        player.EquipStatus = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 362,
            Width = 236,
            Height = 56,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.EquipStatus.Parent = player.EquipPanel;
        player.EquipStatus.FontSize = 14;
        player.EquipStatus.Text = "Lift & drop onto matching slot";
        player.EquipStatus.Visible = true;
    }

    private void CreateEquipSlot(PlayerState player, string slotId, string title, string ruleHint, float y, int order)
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
        btn.Visible = true;

        HudText label = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 88,
            OffsetY = y + 6,
            Width = 148,
            Height = 24,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        label.Parent = player.EquipPanel;
        label.Text = title + " (" + ruleHint + ")";
        label.FontSize = 13;
        label.Weight = HudWeight.Bold;
        label.Visible = true;

        HudText itemName = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 88,
            OffsetY = y + 32,
            Width = 148,
            Height = 40,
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
        if (player.EquipStatus != null) player.EquipStatus.Text = "Lift & drop onto matching slot";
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

    private void UpdateInventoryFooter(PlayerState player)
    {
        if (player == null || player.Inventory == null) return;
        float weight = 0f;
        foreach (InventoryItem item in player.Items)
        {
            weight += 0.45f * Math.Max(1, item.Count);
        }
        player.Inventory.SetFooter(player.Coins + "g  " + player.Gems + " gems", weight, 50f);
    }

    private void OnItemSelected(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        ++selectSeq;
        Log.Write(LogLevel.Info, "HudDeviceNavDemo",
            "SELECT#" + selectSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " item=" + item.Id + " name=" + item.Name + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemUse(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        ++clickSeq;
        Log.Write(LogLevel.Info, "HudDeviceNavDemo",
            "USE#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " item=" + item.Id + " name=" + item.Name + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemDrop(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        ++clickSeq;
        Log.Write(LogLevel.Info, "HudDeviceNavDemo",
            "DROP#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " item=" + item.Id + " name=" + item.Name + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnMoveRequested(SessionId session, InventoryItem item, int destIndex, HudDragData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        int srcIdx = -1;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            if (string.Equals(player.Items[i].Id, item.Id, StringComparison.Ordinal)) { srcIdx = i; break; }
        }
        if (srcIdx < 0) return;

        string kind = "swap";
        if (destIndex >= 0 && destIndex < player.Items.Count && destIndex != srcIdx)
        {
            InventoryItem tmp = player.Items[srcIdx];
            player.Items[srcIdx] = player.Items[destIndex];
            player.Items[destIndex] = tmp;
        }
        else if (destIndex >= player.Items.Count)
        {
            kind = "append";
            InventoryItem moved = player.Items[srcIdx];
            player.Items.RemoveAt(srcIdx);
            player.Items.Add(moved);
        }
        player.Inventory.SetItems(player.Items);
        UpdateInventoryFooter(player);
        ++moveSeq;
        Log.Write(LogLevel.Info, "HudDeviceNavDemo",
            "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " accepted=True kind=" + kind + " item=" + item.Id + " name=" + item.Name +
            " from=" + srcIdx + " to=" + destIndex + " gesture=" + data.GestureId +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnEquipRequested(SessionId session, InventoryItem item, string slotId, HudDragData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        EquipSlotUi slot;
        if (!player.EquipSlots.TryGetValue(slotId, out slot)) return;
        string tag;
        if (!player.ItemTags.TryGetValue(item.Id, out tag)) tag = "Other";
        bool allowed =
            (slotId == "head" && tag == "Hat") ||
            (slotId == "hand" && (tag == "Weapon" || tag == "Tool")) ||
            (slotId == "back" && (tag == "Cloak" || tag == "Shield"));
        ++equipSeq;
        if (!allowed)
        {
            if (player.EquipStatus != null) player.EquipStatus.Text = "Rejected: " + item.Name + " -> " + slot.Title;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False slot=" + slotId + " tag=" + tag + " item=" + item.Id +
                " gesture=" + data.GestureId + " source=" + data.Source + " seq=" + data.Sequence);
            return;
        }
        InventoryItem previous = slot.Equipped;
        int srcIdx = -1;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            if (string.Equals(player.Items[i].Id, item.Id, StringComparison.Ordinal)) { srcIdx = i; break; }
        }
        if (srcIdx >= 0)
        {
            if (previous != null) player.Items[srcIdx] = previous;
            else player.Items.RemoveAt(srcIdx);
        }
        slot.Equipped = item;
        ApplyEquipSlotVisual(slot);
        if (player.EquipStatus != null) player.EquipStatus.Text = "Equipped " + item.Name + " in " + slot.Title;
        player.Inventory.SetItems(player.Items);
        UpdateInventoryFooter(player);
        Log.Write(LogLevel.Info, "HudDeviceNavDemo",
            "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " accepted=True slot=" + slotId + " tag=" + tag + " item=" + item.Id + " name=" + item.Name +
            " gesture=" + data.GestureId + " source=" + data.Source + " seq=" + data.Sequence);
    }

    // ---- Mode 3: Concept 07 (VR HeadSpace team panel + compact OffHand wrist panel) ----
    private void BuildVrConcept07Mode(PlayerState player)
    {
        HudLayer layer = player.Layer;
        SessionId session = player.Session;

        // 1. HeadSpace interactive panel ("Round 3 complete", Coral 12 / Teal 9, Ready / Change Team / Leave)
        player.VrHeadPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.Center,
            Pivot = HudAnchor.Center,
            OffsetX = 0,
            OffsetY = -12,
            Width = 680,
            Height = 328,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.VrHeadPanel.ChildOrder = 0;
        player.VrHeadPanel.Padding = 24f;
        player.VrHeadPanel.InheritTheme();
        player.VrHeadPanel.VrPlacement = HudVrPlacement.HeadSpace;
        player.VrHeadPanel.Visible = true;

        HudText title = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 540,
            Height = 40,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        title.Parent = player.VrHeadPanel;
        title.FontSize = 28;
        title.Weight = HudWeight.Bold;
        title.Text = "Round 3 complete";
        title.Visible = true;

        player.VrSubtitle = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 44,
            Width = 560,
            Height = 28,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.VrSubtitle.Parent = player.VrHeadPanel;
        player.VrSubtitle.FontSize = 18;
        player.VrSubtitle.Text = FormatVrSubtitle(player);
        player.VrSubtitle.Visible = true;

        player.VrCoralScore = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 92,
            Width = 300,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.VrCoralScore.Parent = player.VrHeadPanel;
        player.VrCoralScore.FontSize = 24;
        player.VrCoralScore.Weight = HudWeight.Bold;
        player.VrCoralScore.Text = "Coral   12";
        player.VrCoralScore.Visible = true;

        player.VrTealScore = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 92,
            Width = 300,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.VrTealScore.Parent = player.VrHeadPanel;
        player.VrTealScore.FontSize = 24;
        player.VrTealScore.Weight = HudWeight.Bold;
        player.VrTealScore.Alignment = HudAlignment.Right;
        player.VrTealScore.Text = "Teal   9";
        player.VrTealScore.Visible = true;

        HudProgress bar = layer.CreateProgress(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 152,
            Width = 632,
            Height = 14,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        bar.Parent = player.VrHeadPanel;
        bar.Value = 0.625f;
        bar.Visible = true;

        HudStack btnRow = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 632,
            Height = 76,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        btnRow.Parent = player.VrHeadPanel;
        btnRow.Orientation = HudStackOrientation.Horizontal;
        btnRow.Spacing = 18f;
        btnRow.AutoSize = true;
        btnRow.Visible = true;

        HudButton readyBtn = layer.CreateButton(new HudLayout
        {
            Width = 188,
            Height = 72,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        readyBtn.Parent = btnRow;
        readyBtn.ChildOrder = 0;
        readyBtn.Text = "Ready";
        readyBtn.Style = HudButtonStyle.Primary;
        readyBtn.Visible = true;
        player.Subs.Add(readyBtn.SubscribeToClick(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            player.IsReady = !player.IsReady;
            player.ReadyCount = player.IsReady ? 6 : 5;
            if (player.VrSubtitle != null) player.VrSubtitle.Text = FormatVrSubtitle(player);
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=VR:Ready ready=" + player.IsReady +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        HudButton changeTeamBtn = layer.CreateButton(new HudLayout
        {
            Width = 228,
            Height = 72,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        changeTeamBtn.Parent = btnRow;
        changeTeamBtn.ChildOrder = 1;
        changeTeamBtn.Text = "Change Team";
        changeTeamBtn.Style = HudButtonStyle.Secondary;
        changeTeamBtn.Visible = true;
        player.Subs.Add(changeTeamBtn.SubscribeToClick(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ToggleTeam(player);
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=VR:ChangeTeam team=" + player.TeamName +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        HudButton leaveBtn = layer.CreateButton(new HudLayout
        {
            Width = 164,
            Height = 72,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        leaveBtn.Parent = btnRow;
        leaveBtn.ChildOrder = 2;
        leaveBtn.Text = "Leave";
        leaveBtn.Style = HudButtonStyle.Quiet;
        leaveBtn.Visible = true;
        player.Subs.Add(leaveBtn.SubscribeToClick(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=VR:Leave source=" + data.Source + " seq=" + data.Sequence);
        }));

        // 2. Compact OffHand wrist panel (460x176 fitting cleanly inside 480x240 PlatformSafe, >=64 px targets)
        player.WristPanel = layer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 10,
            OffsetY = -4,
            Width = 460,
            Height = 176,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.WristPanel.ChildOrder = 1;
        player.WristPanel.Padding = 10f;
        player.WristPanel.InheritTheme();
        player.WristPanel.VrPlacement = player.WristPlacement;
        player.WristPanel.Visible = true;

        HudText roundLabel = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 200,
            Height = 22,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        roundLabel.Parent = player.WristPanel;
        roundLabel.FontSize = 15;
        roundLabel.Weight = HudWeight.Bold;
        roundLabel.Text = "ROUND 3";
        roundLabel.Visible = true;

        player.WristCountdown = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 24,
            Width = 180,
            Height = 42,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.WristCountdown.Parent = player.WristPanel;
        player.WristCountdown.FontSize = 32;
        player.WristCountdown.Weight = HudWeight.Bold;
        player.WristCountdown.Countdown(20.0, HudTimeFormat.MinutesSeconds, "", "");
        player.WristCountdown.Visible = true;

        player.WristTeamText = layer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopRight,
            Pivot = HudAnchor.TopRight,
            OffsetX = 0,
            OffsetY = 14,
            Width = 210,
            Height = 32,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.WristTeamText.Parent = player.WristPanel;
        player.WristTeamText.FontSize = 20;
        player.WristTeamText.Weight = HudWeight.Bold;
        player.WristTeamText.Alignment = HudAlignment.Right;
        player.WristTeamText.Text = "Team: " + player.TeamName;
        player.WristTeamText.Visible = true;

        HudStack wristBtns = layer.CreateStack(new HudLayout
        {
            Anchor = HudAnchor.BottomLeft,
            Pivot = HudAnchor.BottomLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 440,
            Height = 68,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        wristBtns.Parent = player.WristPanel;
        wristBtns.Orientation = HudStackOrientation.Horizontal;
        wristBtns.Spacing = 14f;
        wristBtns.AutoSize = true;
        wristBtns.Visible = true;

        HudButton wristTeamBtn = layer.CreateButton(new HudLayout
        {
            Width = 200,
            Height = 68,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        wristTeamBtn.Parent = wristBtns;
        wristTeamBtn.ChildOrder = 0;
        wristTeamBtn.Text = "Swap Team";
        wristTeamBtn.AutoSize = true;
        wristTeamBtn.Style = HudButtonStyle.Secondary;
        wristTeamBtn.Visible = true;
        player.Subs.Add(wristTeamBtn.SubscribeToClick(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ToggleTeam(player);
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=Wrist:SwapTeam team=" + player.TeamName +
                " source=" + data.Source + " seq=" + data.Sequence);
        }));

        HudButton wristLeaveBtn = layer.CreateButton(new HudLayout
        {
            Width = 200,
            Height = 68,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        wristLeaveBtn.Parent = wristBtns;
        wristLeaveBtn.ChildOrder = 1;
        wristLeaveBtn.Text = "Leave";
        wristLeaveBtn.Icon = "leave";
        wristLeaveBtn.Style = HudButtonStyle.Caution;
        wristLeaveBtn.Visible = true;
        player.Subs.Add(wristLeaveBtn.SubscribeToClick(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            ++clickSeq;
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "CLICK#" + clickSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " scope=private target=Wrist:Leave source=" + data.Source + " seq=" + data.Sequence);
        }));
    }

    private static string FormatVrSubtitle(PlayerState player)
    {
        return string.Format("Next round starts in 0:20 · {0} of 8 ready · Team {1}", player.ReadyCount, player.TeamName);
    }

    private static void ToggleTeam(PlayerState player)
    {
        player.TeamName = string.Equals(player.TeamName, "Coral", StringComparison.Ordinal) ? "Teal" : "Coral";
        if (player.VrSubtitle != null) player.VrSubtitle.Text = FormatVrSubtitle(player);
        if (player.WristTeamText != null) player.WristTeamText.Text = "Team: " + player.TeamName;
    }

    // ---- Chat commands ----
    private void OnChatMessage(ChatData data)
    {
        if (string.IsNullOrEmpty(data.Message)) return;
        string msg = data.Message.Trim();
        PlayerState player;
        if (!players.TryGetValue(data.SourceId, out player) || player.Disposed) return;

        if (string.Equals(msg, "/theme native", StringComparison.OrdinalIgnoreCase))
        {
            player.FantasyTheme = false;
            player.Layer.SetTheme(HudTheme.Native);
            if (player.EquipLayer != null) player.EquipLayer.SetTheme(HudTheme.Native);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo", "THEME_SET session=" + player.Session + " theme=native");
        }
        else if (string.Equals(msg, "/theme fantasy", StringComparison.OrdinalIgnoreCase))
        {
            player.FantasyTheme = true;
            player.Layer.SetTheme(HudTheme.Fantasy);
            if (player.EquipLayer != null) player.EquipLayer.SetTheme(HudTheme.Fantasy);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo", "THEME_SET session=" + player.Session + " theme=fantasy");
        }
        else if (string.Equals(msg, "/mode controls", StringComparison.OrdinalIgnoreCase))
        {
            player.Mode = ModeControls;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo", "MODE_SET session=" + player.Session + " mode=controls");
        }
        else if (string.Equals(msg, "/mode inventory", StringComparison.OrdinalIgnoreCase))
        {
            player.Mode = ModeInventory;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo", "MODE_SET session=" + player.Session + " mode=inventory");
        }
        else if (string.Equals(msg, "/mode vr", StringComparison.OrdinalIgnoreCase))
        {
            player.Mode = ModeVr;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "MODE_SET session=" + player.Session + " mode=vr wristPlacement=" + player.WristPlacement);
        }
        else if (string.Equals(msg, "/wrist offhand", StringComparison.OrdinalIgnoreCase))
        {
            SetWristPlacement(player, HudVrPlacement.OffHand);
        }
        else if (string.Equals(msg, "/wrist headspace", StringComparison.OrdinalIgnoreCase))
        {
            SetWristPlacement(player, HudVrPlacement.HeadSpace);
        }
        else if (string.Equals(msg, "/wrist auto", StringComparison.OrdinalIgnoreCase))
        {
            SetWristPlacement(player, HudVrPlacement.Auto);
        }
        else if (string.Equals(msg, "/reset", StringComparison.OrdinalIgnoreCase))
        {
            player.FantasyTheme = false;
            player.VolumeCommitted = 50f;
            player.SegIndex = 1;
            player.TeamName = "Coral";
            player.ReadyCount = 5;
            player.IsReady = false;
            player.WristPlacement = HudVrPlacement.OffHand;
            RebuildPlayerMode(player);
            Log.Write(LogLevel.Info, "HudDeviceNavDemo",
                "RESET session=" + player.Session + " mode=" + player.Mode + " wristPlacement=" + player.WristPlacement + " theme=native");
        }
    }

    private void SetWristPlacement(PlayerState player, HudVrPlacement placement)
    {
        player.WristPlacement = placement;
        if (player.WristPanel != null)
        {
            player.WristPanel.VrPlacement = placement;
        }
        Log.Write(LogLevel.Info, "HudDeviceNavDemo",
            "WRIST_PLACEMENT session=" + player.Session + " placement=" + placement + " applied=" + (player.WristPanel != null));
    }
}
