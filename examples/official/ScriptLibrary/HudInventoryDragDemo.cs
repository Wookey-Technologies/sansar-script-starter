/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>Concept-10 M4c inventory drag/drop and cross-layer equipment exit demo built strictly
/// from public Sansar.Simulation HUD APIs and ScriptLibrary.Hud kits (InventoryGrid, ForEveryPlayer).</summary>
/// <remarks>Each player receives two strictly private HUD layers (no shared broadcast state):
/// (1) Concept 10 Backpack via InventoryGrid with EnableDrag() for rearrange/swap/append via MoveRequested,
///     preserving click-select, details sidebar, Use, Drop, filters, and footer;
/// (2) Separate private Equipment layer with Head/Hand/Back Buttons bound via BindEquipTarget for
///     cross-layer EquipRequested validation (only Hat -> Head, Weapon/Tool -> Hand, Cloak/Shield -> Back).
/// Chat commands (scoped to sender): /theme native, /theme fantasy, /reset, /scroll on|off,
/// /replace-delay [ms], /move-defer on|off, /move-flush.</remarks>
public class HudInventoryDragDemo : SceneObjectScript
{
    private sealed class EquipSlotUi
    {
        internal string SlotId;
        internal string Title;
        internal string RuleHint;
        internal HudButton Button;
        internal HudText Label;
        internal HudText ItemName;
        internal InventoryItem Equipped;
    }

    private sealed class PendingMove
    {
        internal InventoryItem Item;
        internal int DestinationIndex;
        internal HudDragData Data;
    }

    private sealed class PlayerState
    {
        internal SessionId Session;
        internal AgentPrivate Agent;
        internal HudLayer InventoryLayer;
        internal HudLayer EquipLayer;
        internal InventoryGrid Inventory;
        internal HudPanel EquipPanel;
        internal HudText EquipStatus;
        internal HudButton ReopenButton;
        internal IEventSubscription ReopenSub;
        internal IEventSubscription DismissSub;
        internal readonly List<InventoryItem> Items = new List<InventoryItem>();
        internal readonly Dictionary<string, string> ItemTags = new Dictionary<string, string>(StringComparer.Ordinal);
        internal readonly Dictionary<string, EquipSlotUi> EquipSlots = new Dictionary<string, EquipSlotUi>(StringComparer.Ordinal);
        internal bool FantasyTheme;
        internal bool ScrollingEnabled;
        internal bool MoveDefer;
        internal PendingMove DeferredMove;
        internal int Coins = 112;
        internal int Gems = 3;
        internal int ReplaceCount;
        internal bool Disposed;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private ForEveryPlayer perPlayer;
    private int moveSeq;
    private int equipSeq;
    private int selectSeq;
    private int useSeq;
    private int dropSeq;

    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        perPlayer = new ForEveryPlayer(ScenePrivate, "m4c-inventory", OnPlayerReady);
        Log.Write(LogLevel.Info, "HudInventoryDragDemo", "Initialized Concept-10 M4c drag/equip demo");
    }

    private void OnPlayerReady(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var player = new PlayerState
        {
            Session = session,
            Agent = agent,
            InventoryLayer = layer,
            FantasyTheme = false,
            ScrollingEnabled = false,
        };
        try
        {
            layer.SetTheme(HudTheme.Native);
            player.EquipLayer = agent.Client.UI.Hud.CreateLayer("m4c-equip");
            player.EquipLayer.SetTheme(HudTheme.Native);

            player.Inventory = new InventoryGrid(layer, new HudLayout
            {
                Anchor = HudAnchor.CenterLeft,
                Pivot = HudAnchor.CenterLeft,
                OffsetX = 16,
                OffsetY = 0,
                Width = 880,
                Height = 672,
                SafeArea = HudSafeArea.PlatformSafe,
            }, columns: 5, rows: 5);

            BuildEquipPanel(player);
            BuildReopenButton(player);

            player.Inventory.EnableDrag(true);
            foreach (var kv in player.EquipSlots)
            {
                player.Inventory.BindEquipTarget(kv.Key, kv.Value.Button);
            }

            player.Inventory.Selected += (item, data) => OnItemSelected(session, item, data);
            player.Inventory.UseRequested += (item, data) => OnItemUse(session, item, data);
            player.Inventory.DropRequested += (item, data) => OnItemDrop(session, item, data);
            player.Inventory.MoveRequested += (item, destIndex, data) => OnMoveRequested(session, item, destIndex, data);
            player.Inventory.EquipRequested += (item, slotId, data) => OnEquipRequested(session, item, slotId, data);
            player.Inventory.Closed += () => Log.Write(LogLevel.Info, "HudInventoryDragDemo", "CLOSED session=" + session);

            player.DismissSub = layer.SubscribeToDismissed(data =>
            {
                Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                    "DISMISSED session=" + data.SessionId + " reason=" + data.Reason + " seq=" + data.Sequence);
            });

            SeedItems(player, scrolling: false);
            player.Inventory.SetItems(player.Items);
            UpdateFooter(player);
            player.Inventory.Show(true);

            players[session] = player;
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "PLAYER_READY session=" + session + " items=" + player.Items.Count + " theme=native scroll=False");
        }
        catch (Exception ex)
        {
            CleanupPlayer(player);
            Log.Write(LogLevel.Error, "HudInventoryDragDemo", "PLAYER_INIT_FAILED session=" + session + " err=" + ex.Message);
        }
    }

    private void OnUserRemoved(UserData data)
    {
        PlayerState player;
        if (players.TryGetValue(data.User, out player))
        {
            players.Remove(data.User);
            CleanupPlayer(player);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo", "PLAYER_REMOVED session=" + data.User);
        }
    }

    private void CleanupPlayer(PlayerState player)
    {
        if (player == null || player.Disposed) return;
        player.Disposed = true;
        if (player.ReopenSub != null) { player.ReopenSub.Unsubscribe(); player.ReopenSub = null; }
        if (player.DismissSub != null) { player.DismissSub.Unsubscribe(); player.DismissSub = null; }
        if (player.Inventory != null)
        {
            try { player.Inventory.Dispose(); } catch { }
            player.Inventory = null;
        }
        if (player.ReopenButton != null) { try { player.ReopenButton.Remove(); } catch { } player.ReopenButton = null; }
        if (player.EquipLayer != null) { try { player.EquipLayer.Dispose(); } catch { } player.EquipLayer = null; }
        player.EquipPanel = null;
        player.EquipStatus = null;
        player.EquipSlots.Clear();
    }

    private void BuildEquipPanel(PlayerState player)
    {
        HudLayer eqLayer = player.EquipLayer;
        player.EquipPanel = eqLayer.CreatePanel(new HudLayout
        {
            Anchor = HudAnchor.CenterRight,
            Pivot = HudAnchor.CenterRight,
            OffsetX = -12,
            OffsetY = -12,
            Width = 268,
            Height = 456,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.EquipPanel.Padding = 16;
        player.EquipPanel.InheritTheme();
        player.EquipPanel.Visible = true;

        HudText header = eqLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 0,
            OffsetY = 0,
            Width = 236,
            Height = 32,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        header.Parent = player.EquipPanel;
        header.Text = "Equipment";
        header.FontSize = 22;
        header.Weight = HudWeight.Bold;
        header.Visible = true;

        CreateEquipSlot(player, "head", "Head", "Hat only", 44);
        CreateEquipSlot(player, "hand", "Hand", "Weapon/Tool", 148);
        CreateEquipSlot(player, "back", "Back", "Cloak/Shield", 252);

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
        player.EquipStatus.Text = "Drag gear onto matching slot";
        player.EquipStatus.Visible = true;
    }

    private void CreateEquipSlot(PlayerState player, string slotId, string title, string ruleHint, float y)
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
        btn.Variant = HudButtonVariant.Slot;
        btn.Text = title;
        btn.Icon = "";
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
            Label = label,
            ItemName = itemName,
            Equipped = null,
        };
    }

    private void BuildReopenButton(PlayerState player)
    {
        SessionId session = player.Session;
        player.ReopenButton = player.EquipLayer.CreateButton(new HudLayout
        {
            Anchor = HudAnchor.BottomRight,
            Pivot = HudAnchor.BottomRight,
            OffsetX = -16,
            OffsetY = -16,
            Width = 148,
            Height = 44,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        player.ReopenButton.Text = "Backpack";
        player.ReopenButton.Icon = "shop";
        player.ReopenButton.Style = HudButtonStyle.Primary;
        player.ReopenButton.Shortcut = HudShortcut.Action1;
        player.ReopenButton.Tooltip = "Show Backpack";
        player.ReopenButton.Visible = true;
        player.ReopenSub = player.ReopenButton.SubscribeToClick(data =>
        {
            if (data.SessionId != session || player.Disposed) return;
            player.Inventory.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo", "REOPEN session=" + session + " seq=" + data.Sequence);
        });
    }

    private void SeedItems(PlayerState player, bool scrolling)
    {
        player.Items.Clear();
        player.ItemTags.Clear();
        foreach (var kv in player.EquipSlots)
        {
            kv.Value.Equipped = null;
            ApplyEquipSlotVisual(kv.Value);
        }
        if (player.EquipStatus != null)
        {
            player.EquipStatus.Text = "Drag gear onto matching slot";
        }
        player.DeferredMove = null;
        player.Coins = 112;
        player.Gems = 3;

        Color common = new Color(0.55f, 0.60f, 0.65f, 1.0f);
        Color uncommon = new Color(0.42f, 0.80f, 0.36f, 1.0f);
        Color rare = new Color(0.32f, 0.64f, 1.0f, 1.0f);
        Color epic = new Color(0.72f, 0.48f, 1.0f, 1.0f);
        Color legendary = new Color(1.0f, 0.77f, 0.22f, 1.0f);

        Action<string, string, string, int, Color, string, int, string, string> add =
            (id, name, icon, count, rarityColor, desc, pips, category, tag) =>
            {
                player.Items.Add(new InventoryItem(id, name, icon, count, rarityColor, desc, pips, category));
                player.ItemTags[id] = tag;
            };

        // 17 Concept-10 items (rows 0..3 + 2 items on row 3, leaving 8 empty trailing slots on a 5x5 grid)
        add("item-01", "Explorer Hat", "eye", 1, epic,
            "Wide-brimmed expedition hat.\nSlot             Head (Hat)\nWeight           0.6\nValue            160 coins", 3, "Gear", "Hat");
        add("item-02", "Starforged Blade", "target", 1, epic,
            "Balanced expedition blade.\nSlot             Hand (Weapon)\nWeight           2.4\nValue            240 coins", 3, "Gear", "Weapon");
        add("item-03", "Travel Cloak", "leave", 1, rare,
            "Weatherproof expedition mantle.\nSlot             Back (Cloak)\nWeight           1.3\nValue            120 coins", 2, "Gear", "Cloak");
        add("item-04", "Healing Tonic", "brush", 6, uncommon,
            "Restores vitality in the field.\nRestore          45 HP\nWeight           0.4\nValue            18 coins", 1, "Supplies", "Consumable");
        add("item-05", "Clear Water Flask", "play", 12, common,
            "Fresh spring water for long treks.\nHydration        +25\nWeight           0.2\nValue            4 coins", 0, "Supplies", "Consumable");

        add("item-06", "Wisp Lantern", "eye", 1, epic,
            "Reveals hidden paths while held. Burns one ember wisp every minute.\nLight radius     12 m\nWeight           1.5\nValue            80 coins", 3, "Gear", "Tool");
        add("item-07", "Crown of Ember", "photo", 1, legendary,
            "Radiant crest from the upper spire.\nSlot             Head (Hat)\nWeight           0.5\nValue            500 coins", 4, "Gear", "Hat");
        add("item-08", "Vault Key", "settings", 1, rare,
            "Opens the sealed observatory gate.\nUses             1\nWeight           0.1\nValue            Quest item", 2, "Quest", "Quest");
        add("item-09", "Aegis Buckler", "box", 1, uncommon,
            "Lightweight warded shield.\nSlot             Back (Shield)\nWeight           1.8\nValue            75 coins", 1, "Gear", "Shield");
        add("item-10", "Orchard Apple", "shop", 9, common,
            "Crisp provisions from the market.\nStamina          +15\nWeight           0.15\nValue            3 coins", 0, "Supplies", "Consumable");

        add("item-11", "Runestone Shard", "grid", 24, uncommon,
            "Inscribed mineral fragment.\nPower            +4\nWeight           0.1\nValue            12 coins", 1, "Supplies", "Material");
        add("item-12", "Gale Feather", "rotate", 40, common,
            "Light quill prized by fletchers.\nWeight           0.05\nValue            2 coins", 0, "Supplies", "Material");
        add("item-13", "Wayfarer Coin", "hand", 1, common,
            "Old stamped brass token.\nWeight           0.1\nValue            15 coins", 0, "Quest", "Quest");
        add("item-14", "Canyon Map", "box", 1, uncommon,
            "Annotated chart of lower ridges.\nRegion           South Basin\nWeight           0.2\nValue            35 coins", 1, "Quest", "Quest");
        add("item-15", "Ember Wisp", "target", 5, rare,
            "Fuel for a Wisp Lantern.\nBurn time        60 s\nWeight           0.1\nValue            22 coins", 2, "Supplies", "Material");

        add("item-16", "Silverleaf Herb", "brush", 18, common,
            "Aromatic alpine leaf.\nAlchemy          Tier 1\nWeight           0.05\nValue            5 coins", 0, "Supplies", "Material");
        add("item-17", "River Perch", "play", 4, uncommon,
            "Fresh catch wrapped in reeds.\nNutrition        +30\nWeight           0.35\nValue            9 coins", 1, "Supplies", "Consumable");

        if (scrolling)
        {
            // Add 15 extra items (32 total inside a 40-cell scrolling window = 8 rows, 8 trailing empty cells)
            string[] extraNames = new[]
            {
                "Surveyor Pick", "Trail Boots", "Chronicle Seal", "Grapple Hook", "Compass Dial",
                "Signal Flare", "Surveyor Lens", "Field Rations", "Beacon Core", "Astral Sextant",
                "Copper Wire", "Warding Charm", "Archive Tablet", "Bandage Roll", "Campfire Flint",
            };
            string[] extraIcons = new[]
            {
                "build", "leave", "photo", "hand", "rotate",
                "eye", "settings", "shop", "grid", "rotate",
                "build", "eye", "box", "brush", "target",
            };
            Color[] colors = new[] { common, uncommon, rare, epic, legendary };
            for (int i = 0; i < extraNames.Length; ++i)
            {
                int num = 18 + i;
                int pips = i % 5;
                string cat = (i % 3 == 0) ? "Gear" : ((i % 3 == 1) ? "Supplies" : "Quest");
                string tag = (i == 0) ? "Tool" : "Material";
                add("item-" + num, extraNames[i], extraIcons[i], (i % 4) + 1, colors[pips],
                    "Expedition reserve item.\nWeight           0.4\nValue            " + (20 + i * 10) + " coins",
                    pips, cat, tag);
            }
        }
    }

    private void ApplyEquipSlotVisual(EquipSlotUi slot)
    {
        if (slot.Equipped == null)
        {
            slot.Button.Text = slot.Title;
            slot.Button.Icon = "";
            slot.Button.Badge = "";
            slot.Button.RarityPips = 0;
            slot.Button.ClearAccent();
            slot.Button.Tooltip = slot.Title + " (" + slot.RuleHint + ")";
            slot.ItemName.Text = "Empty";
        }
        else
        {
            InventoryItem eq = slot.Equipped;
            slot.Button.Text = eq.Name;
            slot.Button.Icon = eq.Icon;
            slot.Button.Badge = eq.Count > 1 ? eq.Count.ToString() : "";
            slot.Button.RarityPips = eq.RarityPips;
            slot.Button.Accent = eq.RarityColor;
            slot.Button.Tooltip = slot.Title + ": " + eq.Name;
            slot.ItemName.Text = eq.Name;
        }
    }

    private static bool IsAllowedInEquipSlot(string slotId, string tag)
    {
        if (string.Equals(slotId, "head", StringComparison.Ordinal))
        {
            return string.Equals(tag, "Hat", StringComparison.Ordinal);
        }
        if (string.Equals(slotId, "hand", StringComparison.Ordinal))
        {
            return string.Equals(tag, "Weapon", StringComparison.Ordinal) ||
                   string.Equals(tag, "Tool", StringComparison.Ordinal);
        }
        if (string.Equals(slotId, "back", StringComparison.Ordinal))
        {
            return string.Equals(tag, "Cloak", StringComparison.Ordinal) ||
                   string.Equals(tag, "Shield", StringComparison.Ordinal);
        }
        return false;
    }

    private void UpdateFooter(PlayerState player)
    {
        if (player.Inventory == null) return;
        float used = Math.Min(50f, player.Items.Count * 1.15f);
        player.Inventory.SetFooter(
            string.Format("{0} coins     {1} gems", player.Coins, player.Gems),
            used, 50f);
    }

    private void OnMoveRequested(SessionId session, InventoryItem item, int destinationIndex, HudDragData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;

        int srcIdx = -1;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            if (string.Equals(player.Items[i].Id, item.Id, StringComparison.Ordinal))
            {
                srcIdx = i;
                break;
            }
        }
        ++moveSeq;
        if (srcIdx < 0)
        {
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False reason=missing_item item=" + item.Id + " to=" + destinationIndex +
                " seq=" + data.Sequence + " gesture=" + data.GestureId +
                " srcRev=" + data.SourceRevision + " tgtRev=" + data.TargetRevision + " source=" + data.Source);
            return;
        }
        if (destinationIndex == srcIdx)
        {
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False reason=same_index item=" + item.Id + " from=" + srcIdx + " to=" + destinationIndex +
                " seq=" + data.Sequence + " gesture=" + data.GestureId + " source=" + data.Source);
            return;
        }

        string kind = destinationIndex >= player.Items.Count ? "append" : "swap";
        if (player.MoveDefer)
        {
            player.DeferredMove = new PendingMove { Item = item, DestinationIndex = destinationIndex, Data = data };
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=True deferred=True kind=" + kind + " item=" + item.Id + " name=" + item.Name +
                " from=" + srcIdx + " to=" + destinationIndex +
                " seq=" + data.Sequence + " gesture=" + data.GestureId +
                " srcRev=" + data.SourceRevision + " tgtRev=" + data.TargetRevision + " source=" + data.Source);
            return;
        }

        ApplyMoveAndPublish(player, srcIdx, destinationIndex);
        Log.Write(LogLevel.Info, "HudInventoryDragDemo",
            "MOVE_REQUEST#" + moveSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " accepted=True deferred=False kind=" + kind + " item=" + item.Id + " name=" + item.Name +
            " from=" + srcIdx + " to=" + destinationIndex +
            " seq=" + data.Sequence + " gesture=" + data.GestureId +
            " srcRev=" + data.SourceRevision + " tgtRev=" + data.TargetRevision + " source=" + data.Source);
    }

    private void ApplyMoveAndPublish(PlayerState player, int srcIdx, int destinationIndex)
    {
        if (destinationIndex >= player.Items.Count)
        {
            InventoryItem moved = player.Items[srcIdx];
            player.Items.RemoveAt(srcIdx);
            player.Items.Add(moved);
        }
        else if (destinationIndex >= 0 && destinationIndex < player.Items.Count)
        {
            InventoryItem tmp = player.Items[destinationIndex];
            player.Items[destinationIndex] = player.Items[srcIdx];
            player.Items[srcIdx] = tmp;
        }
        player.Inventory.SetItems(player.Items);
        UpdateFooter(player);
    }

    private void OnEquipRequested(SessionId session, InventoryItem item, string slotId, HudDragData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;

        ++equipSeq;
        EquipSlotUi slot;
        if (!player.EquipSlots.TryGetValue(slotId, out slot))
        {
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False reason=unknown_slot slot=" + slotId + " item=" + item.Id +
                " seq=" + data.Sequence + " gesture=" + data.GestureId + " source=" + data.Source);
            return;
        }
        int srcIdx = -1;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            if (string.Equals(player.Items[i].Id, item.Id, StringComparison.Ordinal))
            {
                srcIdx = i;
                break;
            }
        }
        string tag;
        if (srcIdx < 0 || !player.ItemTags.TryGetValue(item.Id, out tag))
        {
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False reason=missing_item slot=" + slotId + " item=" + item.Id +
                " seq=" + data.Sequence + " gesture=" + data.GestureId + " source=" + data.Source);
            return;
        }
        if (!IsAllowedInEquipSlot(slotId, tag))
        {
            if (player.EquipStatus != null)
            {
                player.EquipStatus.Text = "Rejected: " + slot.Title + " needs " + slot.RuleHint;
            }
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
                " accepted=False reason=rule_mismatch slot=" + slotId + " tag=" + tag +
                " item=" + item.Id + " name=" + item.Name +
                " seq=" + data.Sequence + " gesture=" + data.GestureId +
                " srcRev=" + data.SourceRevision + " tgtRev=" + data.TargetRevision + " source=" + data.Source);
            return;
        }

        InventoryItem previous = slot.Equipped;
        slot.Equipped = item;
        if (previous != null)
        {
            player.Items[srcIdx] = previous;
        }
        else
        {
            player.Items.RemoveAt(srcIdx);
        }
        ApplyEquipSlotVisual(slot);
        if (player.EquipStatus != null)
        {
            player.EquipStatus.Text = slot.Title + ": " + item.Name;
        }
        player.Inventory.SetItems(player.Items);
        UpdateFooter(player);

        Log.Write(LogLevel.Info, "HudInventoryDragDemo",
            "EQUIP_REQUEST#" + equipSeq + " session=" + data.SessionId + " agent=" + data.AgentId +
            " accepted=True slot=" + slotId + " tag=" + tag +
            " item=" + item.Id + " name=" + item.Name +
            " seq=" + data.Sequence + " gesture=" + data.GestureId +
            " srcRev=" + data.SourceRevision + " tgtRev=" + data.TargetRevision + " source=" + data.Source);
    }

    private void OnItemSelected(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        ++selectSeq;
        Log.Write(LogLevel.Info, "HudInventoryDragDemo",
            "SELECT#" + selectSeq + " session=" + data.SessionId + " item=" + item.Id + " name=" + item.Name +
            " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemUse(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        int remaining = 0;
        for (int i = 0; i < player.Items.Count; ++i)
        {
            if (string.Equals(player.Items[i].Id, item.Id, StringComparison.Ordinal))
            {
                if (item.Count > 1)
                {
                    remaining = item.Count - 1;
                    player.Items[i] = new InventoryItem(item.Id, item.Name, item.Icon, remaining,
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
        UpdateFooter(player);
        ++useSeq;
        Log.Write(LogLevel.Info, "HudInventoryDragDemo",
            "USE#" + useSeq + " session=" + data.SessionId + " item=" + item.Id + " name=" + item.Name +
            " remaining=" + remaining + " items=" + player.Items.Count + " seq=" + data.Sequence);
    }

    private void OnItemDrop(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState player;
        if (!players.TryGetValue(session, out player) || player.Disposed || data.SessionId != session) return;
        player.Items.RemoveAll(x => string.Equals(x.Id, item.Id, StringComparison.Ordinal));
        player.Inventory.SetItems(player.Items);
        UpdateFooter(player);
        ++dropSeq;
        Log.Write(LogLevel.Info, "HudInventoryDragDemo",
            "DROP#" + dropSeq + " session=" + data.SessionId + " item=" + item.Id + " name=" + item.Name +
            " items=" + player.Items.Count + " seq=" + data.Sequence);
    }

    private void OnChatMessage(ChatData data)
    {
        if (string.IsNullOrEmpty(data.Message)) return;
        string msg = data.Message.Trim();
        PlayerState player;
        if (!players.TryGetValue(data.SourceId, out player) || player.Disposed) return;

        if (string.Equals(msg, "/theme native", StringComparison.OrdinalIgnoreCase))
        {
            player.FantasyTheme = false;
            player.InventoryLayer.SetTheme(HudTheme.Native);
            player.EquipLayer.SetTheme(HudTheme.Native);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo", "THEME_SET session=" + player.Session + " theme=native");
        }
        else if (string.Equals(msg, "/theme fantasy", StringComparison.OrdinalIgnoreCase))
        {
            player.FantasyTheme = true;
            player.InventoryLayer.SetTheme(HudTheme.Fantasy);
            player.EquipLayer.SetTheme(HudTheme.Fantasy);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo", "THEME_SET session=" + player.Session + " theme=fantasy");
        }
        else if (string.Equals(msg, "/reset", StringComparison.OrdinalIgnoreCase))
        {
            SeedItems(player, player.ScrollingEnabled);
            player.Inventory.SetItems(player.Items);
            UpdateFooter(player);
            player.Inventory.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "INV_RESET session=" + player.Session + " items=" + player.Items.Count + " scroll=" + player.ScrollingEnabled);
        }
        else if (string.Equals(msg, "/scroll on", StringComparison.OrdinalIgnoreCase))
        {
            player.ScrollingEnabled = true;
            player.Inventory.SetScrolling(true, 40);
            SeedItems(player, scrolling: true);
            player.Inventory.SetItems(player.Items);
            UpdateFooter(player);
            player.Inventory.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "SCROLL_MODE session=" + player.Session + " enabled=True items=" + player.Items.Count);
        }
        else if (string.Equals(msg, "/scroll off", StringComparison.OrdinalIgnoreCase))
        {
            player.ScrollingEnabled = false;
            player.Inventory.SetScrolling(false);
            SeedItems(player, scrolling: false);
            player.Inventory.SetItems(player.Items);
            UpdateFooter(player);
            player.Inventory.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "SCROLL_MODE session=" + player.Session + " enabled=False items=" + player.Items.Count);
        }
        else if (string.Equals(msg, "/move-defer on", StringComparison.OrdinalIgnoreCase))
        {
            player.MoveDefer = true;
            player.DeferredMove = null;
            Log.Write(LogLevel.Info, "HudInventoryDragDemo", "MOVE_DEFER session=" + player.Session + " deferred=True");
        }
        else if (string.Equals(msg, "/move-defer off", StringComparison.OrdinalIgnoreCase))
        {
            player.MoveDefer = false;
            player.DeferredMove = null;
            Log.Write(LogLevel.Info, "HudInventoryDragDemo", "MOVE_DEFER session=" + player.Session + " deferred=False");
        }
        else if (string.Equals(msg, "/move-flush", StringComparison.OrdinalIgnoreCase))
        {
            PendingMove pending = player.DeferredMove;
            player.DeferredMove = null;
            if (pending != null)
            {
                int srcIdx = -1;
                for (int i = 0; i < player.Items.Count; ++i)
                {
                    if (string.Equals(player.Items[i].Id, pending.Item.Id, StringComparison.Ordinal))
                    {
                        srcIdx = i;
                        break;
                    }
                }
                if (srcIdx >= 0)
                {
                    ApplyMoveAndPublish(player, srcIdx, pending.DestinationIndex);
                    Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                        "MOVE_FLUSH session=" + player.Session + " item=" + pending.Item.Id +
                        " from=" + srcIdx + " to=" + pending.DestinationIndex);
                }
            }
        }
        else if (msg.StartsWith("/replace-delay", StringComparison.OrdinalIgnoreCase))
        {
            int delayMs = 350;
            string[] parts = msg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                int parsed;
                if (int.TryParse(parts[1], out parsed))
                {
                    delayMs = Math.Max(50, Math.Min(4000, parsed));
                }
            }
            SessionId targetSession = player.Session;
            Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                "REPLACE_SCHEDULED session=" + targetSession + " delayMs=" + delayMs);
            Timer.Create(TimeSpan.FromMilliseconds(delayMs), () =>
            {
                PlayerState cur;
                if (!players.TryGetValue(targetSession, out cur) || cur.Disposed) return;
                if (cur.Items.Count >= 2)
                {
                    InventoryItem first = cur.Items[0];
                    cur.Items[0] = cur.Items[1];
                    cur.Items[1] = first;
                }
                ++cur.ReplaceCount;
                cur.Inventory.SetItems(cur.Items);
                UpdateFooter(cur);
                Log.Write(LogLevel.Info, "HudInventoryDragDemo",
                    "REPLACE_APPLIED#" + cur.ReplaceCount + " session=" + targetSession + " items=" + cur.Items.Count);
            });
        }
    }
}
