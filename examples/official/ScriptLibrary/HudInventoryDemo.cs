/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using ScriptLibrary.Hud;

/// <summary>Concept-10 Native inventory exit demo built strictly from public Sansar.Simulation HUD APIs
/// and ScriptLibrary.Hud kits (InventoryGrid, Stepper, Dialog, ForEveryPlayer).</summary>
/// <remarks>Provides 31 distinct records across two pages with All/Gear/Supplies/Quest tabs, 5x5 76px Slots
/// (gap 10), stack counts, five rarity tiers (0..4 pips), partial second page, details sidebar with Use/Drop,
/// currency and weight footer, close/reopen, Stepper and Dialog smoke kits, a coexisting second owner HUD layer,
/// and one-shot chat triggers for live stale-page/filter/reorder cancellation verification.</remarks>
public class HudInventoryDemo : SceneObjectScript
{
    private sealed class PlayerState
    {
        internal SessionId Session;
        internal AgentPrivate Agent;
        internal HudLayer InventoryLayer;
        internal HudLayer CoexistLayer;
        internal InventoryGrid Inventory;
        internal Stepper QuantityStepper;
        internal Dialog ConfirmDialog;
        internal HudButton ReopenButton;
        internal HudButton DialogButton;
        internal HudText CoexistLabel;
        internal HudProgress CoexistBar;
        internal HudButton CoexistPingButton;
        internal IEventSubscription ReopenSub;
        internal IEventSubscription DialogBtnSub;
        internal IEventSubscription CoexistPingSub;
        internal IEventSubscription DismissSub;
        internal IEventSubscription TriggerCmdSub;
        internal int LocalPings;
        internal bool Disposed;
    }

    private readonly Dictionary<SessionId, PlayerState> players = new Dictionary<SessionId, PlayerState>();
    private readonly List<InventoryItem> authoritativeItems = new List<InventoryItem>();
    private ForEveryPlayer perPlayer;
    private HudLayer broadcastLayer;
    private HudText broadcastText;
    private HudProgress broadcastBar;

    private int selectedCount;
    private int useCount;
    private int dropCount;
    private int closedCount;
    private int stepperCount;
    private int dialogActionCount;
    private int dialogClosedCount;
    private int coexistPingCount;
    private int dismissCount;
    private int worldCmdCount;
    private int coins = 112;
    private int gems = 3;

    public override void Init()
    {
        SeedAuthoritativeItems();
        BuildBroadcastLayer();
        ScenePrivate.User.Subscribe(User.RemoveUser, OnUserRemoved);
        ScenePrivate.Chat.Subscribe(0, OnChatMessage);
        perPlayer = new ForEveryPlayer(ScenePrivate, "native-backpack", BuildPlayerHud);
        Log.Write(LogLevel.Info, "HudInventoryDemo", "Initialized Concept-10 Native inventory demo items=" + authoritativeItems.Count);
    }

    private void SeedAuthoritativeItems()
    {
        authoritativeItems.Clear();
        Color common = new Color(0.55f, 0.60f, 0.65f, 1.0f);
        Color uncommon = new Color(0.42f, 0.80f, 0.36f, 1.0f);
        Color rare = new Color(0.32f, 0.64f, 1.0f, 1.0f);
        Color epic = new Color(0.72f, 0.48f, 1.0f, 1.0f);
        Color legendary = new Color(1.0f, 0.77f, 0.22f, 1.0f);

        // Page 1 (25 items): rows 0..4, closely matching Concept 10 rarity/pip/count rhythm
        authoritativeItems.Add(new InventoryItem("item-01", "Starforged Blade", "target", 1, epic,
            "Balanced expedition blade.\nAttack           42\nWeight           2.4\nValue            240 coins", 3, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-02", "Surveyor Pick", "build", 1, rare,
            "Reinforced prospecting pick.\nHarvest          +30%\nWeight           2.1\nValue            110 coins", 2, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-03", "Aegis Buckler", "box", 1, uncommon,
            "Lightweight warded shield.\nDefense          18\nWeight           1.8\nValue            75 coins", 1, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-04", "Healing Tonic", "brush", 6, uncommon,
            "Restores vitality in the field.\nRestore          45 HP\nWeight           0.4\nValue            18 coins", 1, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-05", "Clear Water Flask", "play", 12, common,
            "Fresh spring water for long treks.\nHydration        +25\nWeight           0.2\nValue            4 coins", 0, "Supplies"));

        authoritativeItems.Add(new InventoryItem("item-06", "Wisp Lantern", "eye", 1, epic,
            "Reveals hidden paths while held.\nBurns one ember wisp every minute.\n\nLight radius     12 m\nWeight           1.5\nValue            80 coins", 3, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-07", "Sunfire Prism", "photo", 2, legendary,
            "Crystalline focus from the upper spire.\nCharge           Full\nWeight           0.6\nValue            500 coins", 4, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-08", "Vault Key", "settings", 1, rare,
            "Opens the sealed observatory gate.\nUses             1\nWeight           0.1\nValue            Quest item", 2, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-09", "Trail Boots", "leave", 3, common,
            "Sturdy woven travel boots.\nSpeed            +8%\nWeight           1.1\nValue            24 coins", 0, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-10", "Orchard Apple", "shop", 9, common,
            "Crisp provisions from the market.\nStamina          +15\nWeight           0.15\nValue            3 coins", 0, "Supplies"));

        authoritativeItems.Add(new InventoryItem("item-11", "Runestone Shard", "grid", 24, uncommon,
            "Inscribed mineral fragment.\nPower            +4\nWeight           0.1\nValue            12 coins", 1, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-12", "Gale Feather", "rotate", 40, common,
            "Light quill prized by fletchers.\nWeight           0.05\nValue            2 coins", 0, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-13", "Wayfarer Coin", "hand", 1, common,
            "Old stamped brass token.\nWeight           0.1\nValue            15 coins", 0, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-14", "Canyon Map", "box", 1, uncommon,
            "Annotated chart of lower ridges.\nRegion           South Basin\nWeight           0.2\nValue            35 coins", 1, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-15", "Ember Wisp", "target", 5, rare,
            "Fuel for a Wisp Lantern.\nBurn time        60 s\nWeight           0.1\nValue            22 coins", 2, "Supplies"));

        authoritativeItems.Add(new InventoryItem("item-16", "Silverleaf Herb", "brush", 18, common,
            "Aromatic alpine leaf.\nAlchemy          Tier 1\nWeight           0.05\nValue            5 coins", 0, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-17", "River Perch", "play", 4, uncommon,
            "Fresh catch wrapped in reeds.\nNutrition        +30\nWeight           0.35\nValue            9 coins", 1, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-18", "Chronicle Seal", "photo", 1, legendary,
            "Royal wax seal of the archive.\nTier             Relic\nWeight           0.2\nValue            420 coins", 4, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-19", "Grapple Hook", "hand", 1, rare,
            "Forged iron climbing anchor.\nReach            18 m\nWeight           1.6\nValue            95 coins", 2, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-20", "Compass Dial", "rotate", 1, uncommon,
            "Points toward charted beacons.\nWeight           0.3\nValue            48 coins", 1, "Gear"));

        authoritativeItems.Add(new InventoryItem("item-21", "Signal Flare", "eye", 7, uncommon,
            "High-altitude visibility beacon.\nDuration         30 s\nWeight           0.2\nValue            14 coins", 1, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-22", "Surveyor Lens", "settings", 1, epic,
            "Multi-spectrum optic assembly.\nZoom             8x\nWeight           0.5\nValue            185 coins", 3, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-23", "Field Rations", "shop", 11, common,
            "Packed dry expedition rations.\nStamina          +25\nWeight           0.2\nValue            6 coins", 0, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-24", "Beacon Core", "grid", 2, epic,
            "Resonant relay core.\nOutput           High\nWeight           1.2\nValue            260 coins", 3, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-25", "Travel Cloak", "leave", 1, rare,
            "Weatherproof expedition mantle.\nWarmth           +20\nWeight           1.3\nValue            120 coins", 2, "Gear"));

        // Page 2 (6 items -> partial last page with 19 disabled empty Slots)
        authoritativeItems.Add(new InventoryItem("item-26", "Astral Sextant", "rotate", 1, legendary,
            "Celestial navigation instrument.\nPrecision        Max\nWeight           0.9\nValue            640 coins", 4, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-27", "Copper Wire", "build", 15, common,
            "Spool of conductive wire.\nWeight           0.1\nValue            4 coins", 0, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-28", "Warding Charm", "eye", 3, rare,
            "Carved talisman against fog.\nDuration         5 min\nWeight           0.2\nValue            65 coins", 2, "Gear"));
        authoritativeItems.Add(new InventoryItem("item-29", "Archive Tablet", "box", 1, epic,
            "Etched slate from sector four.\nWeight           1.4\nValue            210 coins", 3, "Quest"));
        authoritativeItems.Add(new InventoryItem("item-30", "Bandage Roll", "brush", 8, common,
            "Clean linen field dressing.\nRestore          20 HP\nWeight           0.1\nValue            5 coins", 0, "Supplies"));
        authoritativeItems.Add(new InventoryItem("item-31", "Campfire Flint", "target", 2, uncommon,
            "Reliable striker stone.\nWeight           0.25\nValue            16 coins", 1, "Supplies"));
    }

    private void BuildBroadcastLayer()
    {
        broadcastLayer = ScenePrivate.Hud.CreateLayer("inventory-broadcast");
        broadcastText = broadcastLayer.CreateText(new HudLayout
        {
            Anchor = HudAnchor.TopLeft,
            Pivot = HudAnchor.TopLeft,
            OffsetX = 24,
            OffsetY = 18,
            Width = 300,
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
            OffsetY = 44,
            Width = 220,
            Height = 8,
            SafeArea = HudSafeArea.PlatformSafe,
        });
        broadcastBar.FillColor = new Color(0.106f, 0.741f, 0.816f, 1.0f);
        broadcastBar.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
        broadcastBar.Visible = true;
        UpdateBroadcastBanner();
    }

    private void BuildPlayerHud(AgentPrivate agent, HudLayer layer)
    {
        SessionId session = agent.AgentInfo.SessionId;
        var state = new PlayerState { Session = session, Agent = agent, InventoryLayer = layer };
        try
        {
            state.Inventory = new InventoryGrid(layer, new HudLayout
            {
                Anchor = HudAnchor.Center,
                Pivot = HudAnchor.Center,
                OffsetX = 0,
                OffsetY = 0,
                Width = 880,
                Height = 672,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.Inventory.Selected += (item, data) => OnItemSelected(session, item, data);
            state.Inventory.UseRequested += (item, data) => OnItemUseOrDrop(session, item, data, false);
            state.Inventory.DropRequested += (item, data) => OnItemUseOrDrop(session, item, data, true);
            state.Inventory.Closed += () => OnInventoryClosed(session);

            // Reopen button (BottomRight, Action1) + Dialog smoke trigger button beside it
            state.ReopenButton = layer.CreateButton(new HudLayout
            {
                Anchor = HudAnchor.BottomRight,
                Pivot = HudAnchor.BottomRight,
                OffsetX = -24,
                OffsetY = -24,
                Width = 148,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.ReopenButton.Text = "Backpack";
            state.ReopenButton.Icon = "shop";
            state.ReopenButton.Style = HudButtonStyle.Primary;
            state.ReopenButton.Shortcut = HudShortcut.Action1;
            state.ReopenButton.Tooltip = "Open Backpack";
            state.ReopenButton.Visible = true;
            state.ReopenSub = state.ReopenButton.SubscribeToClick(data =>
            {
                if (data.SessionId != session || state.Disposed) return;
                state.Inventory.Show(true);
                Log.Write(LogLevel.Info, "HudInventoryDemo", "REOPEN session=" + session + " seq=" + data.Sequence);
            });

            state.DialogButton = layer.CreateButton(new HudLayout
            {
                Anchor = HudAnchor.BottomRight,
                Pivot = HudAnchor.BottomRight,
                OffsetX = -182,
                OffsetY = -24,
                Width = 120,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.DialogButton.Text = "Notice";
            state.DialogButton.Icon = "settings";
            state.DialogButton.Style = HudButtonStyle.Secondary;
            state.DialogButton.Tooltip = "Open Dialog smoke check";
            state.DialogButton.Visible = true;
            state.DialogBtnSub = state.DialogButton.SubscribeToClick(data =>
            {
                if (data.SessionId != session || state.Disposed) return;
                state.ConfirmDialog.Show(true);
                Log.Write(LogLevel.Info, "HudInventoryDemo", "DIALOG_OPEN session=" + session + " seq=" + data.Sequence);
            });

            // Small Stepper kit (BottomLeft) for Stepper smoke check
            state.QuantityStepper = new Stepper(layer, 1, 5, 2, 1, new HudLayout
            {
                Anchor = HudAnchor.BottomLeft,
                Pivot = HudAnchor.BottomLeft,
                OffsetX = 24,
                OffsetY = -24,
                Width = 320,
                Height = 72,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.QuantityStepper.Changed += (val, data) =>
            {
                if (data.SessionId != session || state.Disposed) return;
                ++stepperCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "STEPPER#" + stepperCount + " session=" + session + " value=" + val + " source=" + data.Source + " seq=" + data.Sequence);
            };

            // Small Dialog kit (hidden initially) for Dialog smoke check
            state.ConfirmDialog = new Dialog(layer, "Expedition Notice", "Confirm stash action or close this dialog.", new HudLayout
            {
                Anchor = HudAnchor.Center,
                Pivot = HudAnchor.Center,
                OffsetX = 0,
                OffsetY = 0,
                Width = 440,
                Height = 260,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.ConfirmDialog.AddAction("Confirm", data =>
            {
                if (data.SessionId != session || state.Disposed) return;
                ++dialogActionCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "DIALOG_ACTION#" + dialogActionCount + " session=" + session + " action=Confirm seq=" + data.Sequence);
                state.ConfirmDialog.Hide();
            }, HudButtonStyle.Primary);
            state.ConfirmDialog.AddAction("Keep Open", data =>
            {
                if (data.SessionId != session || state.Disposed) return;
                ++dialogActionCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "DIALOG_ACTION#" + dialogActionCount + " session=" + session + " action=KeepOpen seq=" + data.Sequence);
            }, HudButtonStyle.Secondary);
            state.ConfirmDialog.Closed += () =>
            {
                if (state.Disposed) return;
                ++dialogClosedCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo", "DIALOG_CLOSED#" + dialogClosedCount + " session=" + session);
            };

            // Coexisting second private HUD layer for the same owner (within 128 counted-element quota)
            state.CoexistLayer = agent.Client.UI.Hud.CreateLayer("owner-coexist");
            HudPanel strip = state.CoexistLayer.CreatePanel(new HudLayout
            {
                Anchor = HudAnchor.TopRight,
                Pivot = HudAnchor.TopRight,
                OffsetX = -24,
                OffsetY = 20,
                Width = 300,
                Height = 88,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            strip.Padding = 10;
            strip.CornerRadius = 10;
            strip.Visible = true;

            state.CoexistLabel = state.CoexistLayer.CreateText(new HudLayout
            {
                Anchor = HudAnchor.TopLeft,
                Pivot = HudAnchor.TopLeft,
                OffsetX = 0,
                OffsetY = 0,
                Width = 172,
                Height = 24,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.CoexistLabel.Parent = strip;
            state.CoexistLabel.FontSize = 14;
            state.CoexistLabel.Weight = HudWeight.Bold;
            state.CoexistLabel.Color = Color.White;
            state.CoexistLabel.Visible = true;

            state.CoexistBar = state.CoexistLayer.CreateProgress(new HudLayout
            {
                Anchor = HudAnchor.BottomLeft,
                Pivot = HudAnchor.BottomLeft,
                OffsetX = 0,
                OffsetY = 0,
                Width = 172,
                Height = 8,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.CoexistBar.Parent = strip;
            state.CoexistBar.FillColor = new Color(0.18f, 0.85f, 0.56f, 1.0f);
            state.CoexistBar.TrackColor = new Color(0.11f, 0.14f, 0.17f, 0.72f);
            state.CoexistBar.Visible = true;

            state.CoexistPingButton = state.CoexistLayer.CreateButton(new HudLayout
            {
                Anchor = HudAnchor.CenterRight,
                Pivot = HudAnchor.CenterRight,
                OffsetX = 0,
                OffsetY = 0,
                Width = 76,
                Height = 44,
                SafeArea = HudSafeArea.PlatformSafe,
            });
            state.CoexistPingButton.Parent = strip;
            state.CoexistPingButton.Text = "Ping";
            state.CoexistPingButton.Style = HudButtonStyle.Secondary;
            state.CoexistPingButton.Visible = true;
            state.CoexistPingSub = state.CoexistPingButton.SubscribeToClick(data =>
            {
                if (data.SessionId != session || state.Disposed) return;
                ++state.LocalPings;
                ++coexistPingCount;
                state.CoexistPingButton.Badge = state.LocalPings.ToString();
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "COEXIST_PING#" + coexistPingCount + " session=" + session + " localPings=" + state.LocalPings + " seq=" + data.Sequence);
            });

            state.DismissSub = layer.SubscribeToDismissed(data =>
            {
                if (data.SessionId != session || state.Disposed) return;
                ++dismissCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "DISMISSED#" + dismissCount + " session=" + session + " layer=" + data.LayerId + " reason=" + data.Reason + " seq=" + data.Sequence);
            });

            state.TriggerCmdSub = agent.Client.SubscribeToCommand("Trigger", CommandAction.Pressed, (CommandData data) =>
            {
                ++worldCmdCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "WORLD_CMD#" + worldCmdCount + " session=" + session + " cmd=Trigger action=" + data.Action);
            }, (CancelData cancel) => { });

            players[session] = state;
            PushSnapshotToPlayer(state);
            state.Inventory.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDemo",
                "Built inventory HUD for session=" + session + " items=" + authoritativeItems.Count + " activePlayers=" + players.Count);
        }
        catch
        {
            DisposePlayerState(state);
            throw;
        }
    }

    private float ComputeTotalWeight()
    {
        float w = 0.0f;
        for (int i = 0; i < authoritativeItems.Count; ++i)
        {
            w += 0.5f + authoritativeItems[i].Count * 0.1f;
        }
        return w;
    }

    private void PushSnapshotToPlayer(PlayerState state)
    {
        if (state == null || state.Disposed || state.Inventory == null) return;
        float weight = ComputeTotalWeight();
        state.Inventory.SetItems(authoritativeItems);
        state.Inventory.SetFooter(coins + " coins     " + gems + " gems", weight, 50.0f);
        if (state.CoexistLabel != null)
        {
            state.CoexistLabel.Text = "Stash " + authoritativeItems.Count + " items";
        }
        if (state.CoexistBar != null)
        {
            state.CoexistBar.Value = Math.Min(1.0f, weight / 50.0f);
        }
    }

    private void PushSnapshotToAllPlayers()
    {
        UpdateBroadcastBanner();
        foreach (PlayerState st in players.Values)
        {
            PushSnapshotToPlayer(st);
        }
    }

    private void UpdateBroadcastBanner()
    {
        float weight = ComputeTotalWeight();
        if (broadcastText != null)
        {
            broadcastText.Text = "Expedition Stash - " + authoritativeItems.Count + " stacks";
        }
        if (broadcastBar != null)
        {
            broadcastBar.Value = Math.Min(1.0f, weight / 50.0f);
        }
    }

    private void OnItemSelected(SessionId session, InventoryItem item, HudClickData data)
    {
        PlayerState state;
        if (data.SessionId != session || !players.TryGetValue(session, out state) || state.Disposed) return;
        ++selectedCount;
        Log.Write(LogLevel.Info, "HudInventoryDemo",
            "SELECTED#" + selectedCount + " session=" + session + " id=" + item.Id + " name=" + item.Name +
            " count=" + item.Count + " source=" + data.Source + " seq=" + data.Sequence);
    }

    private void OnItemUseOrDrop(SessionId session, InventoryItem request, HudClickData data, bool isDrop)
    {
        PlayerState state;
        if (data.SessionId != session || !players.TryGetValue(session, out state) || state.Disposed) return;
        for (int i = 0; i < authoritativeItems.Count; ++i)
        {
            InventoryItem cur = authoritativeItems[i];
            if (!StringComparer.Ordinal.Equals(cur.Id, request.Id) || cur.Count < 1) continue;
            int remaining;
            if (isDrop || cur.Count == 1)
            {
                authoritativeItems.RemoveAt(i);
                remaining = 0;
            }
            else
            {
                remaining = cur.Count - 1;
                authoritativeItems[i] = new InventoryItem(cur.Id, cur.Name, cur.Icon, remaining,
                    cur.RarityColor, cur.Description, cur.RarityPips, cur.Category);
            }
            if (isDrop)
            {
                ++dropCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "DROP#" + dropCount + " session=" + session + " id=" + cur.Id + " name=" + cur.Name +
                    " remaining=" + remaining + " source=" + data.Source + " seq=" + data.Sequence);
            }
            else
            {
                ++useCount;
                Log.Write(LogLevel.Info, "HudInventoryDemo",
                    "USE#" + useCount + " session=" + session + " id=" + cur.Id + " name=" + cur.Name +
                    " remaining=" + remaining + " source=" + data.Source + " seq=" + data.Sequence);
            }
            PushSnapshotToAllPlayers();
            return;
        }
    }

    private void OnInventoryClosed(SessionId session)
    {
        PlayerState state;
        if (!players.TryGetValue(session, out state) || state.Disposed) return;
        ++closedCount;
        Log.Write(LogLevel.Info, "HudInventoryDemo", "CLOSED#" + closedCount + " session=" + session);
    }

    private void OnChatMessage(ChatData data)
    {
        if (string.IsNullOrEmpty(data.Message)) return;
        string msg = data.Message.Trim();
        PlayerState state;
        if (!players.TryGetValue(data.SourceId, out state) || state.Disposed) return;

        if (msg == "/inv show")
        {
            state.Inventory.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDemo", "CHAT show session=" + data.SourceId);
        }
        else if (msg == "/inv hide")
        {
            state.Inventory.Hide();
            Log.Write(LogLevel.Info, "HudInventoryDemo", "CHAT hide session=" + data.SourceId);
        }
        else if (msg == "/inv page0")
        {
            state.Inventory.SetPage(0);
            Log.Write(LogLevel.Info, "HudInventoryDemo", "CHAT page0 session=" + data.SourceId);
        }
        else if (msg == "/inv page1")
        {
            state.Inventory.SetPage(1);
            Log.Write(LogLevel.Info, "HudInventoryDemo", "CHAT page1 session=" + data.SourceId);
        }
        else if (msg == "/inv reorder")
        {
            ReorderFirstTwo(data.SourceId);
        }
        else if (msg == "/delay page")
        {
            SessionId target = data.SourceId;
            Timer.Create(TimeSpan.FromMilliseconds(300), () =>
            {
                PlayerState cur;
                if (!players.TryGetValue(target, out cur) || cur.Disposed) return;
                cur.Inventory.SetPage(cur.Inventory.Page == 0 ? 1 : 0);
                Log.Write(LogLevel.Info, "HudInventoryDemo", "DELAY_PAGE session=" + target + " page=" + cur.Inventory.Page);
            });
        }
        else if (msg == "/delay filter")
        {
            SessionId target = data.SourceId;
            Timer.Create(TimeSpan.FromMilliseconds(300), () =>
            {
                PlayerState cur;
                if (!players.TryGetValue(target, out cur) || cur.Disposed) return;
                cur.Inventory.SetFilters(new[] { "Gear", "Supplies", "Quest" });
                Log.Write(LogLevel.Info, "HudInventoryDemo", "DELAY_FILTER session=" + target);
            });
        }
        else if (msg == "/delay reorder")
        {
            SessionId target = data.SourceId;
            Timer.Create(TimeSpan.FromMilliseconds(300), () => ReorderFirstTwo(target));
        }
        else if (msg == "/dialog on")
        {
            state.ConfirmDialog.Show(true);
            Log.Write(LogLevel.Info, "HudInventoryDemo", "CHAT dialog_on session=" + data.SourceId);
        }
        else if (msg == "/dialog off")
        {
            state.ConfirmDialog.Hide();
            Log.Write(LogLevel.Info, "HudInventoryDemo", "CHAT dialog_off session=" + data.SourceId);
        }
        else if (msg == "/dispose")
        {
            DisposePlayerState(state);
            players.Remove(data.SourceId);
            Log.Write(LogLevel.Info, "HudInventoryDemo", "DISPOSED session=" + data.SourceId);
        }
    }

    private void ReorderFirstTwo(SessionId session)
    {
        if (authoritativeItems.Count < 2) return;
        InventoryItem first = authoritativeItems[0];
        authoritativeItems[0] = authoritativeItems[1];
        authoritativeItems[1] = first;
        PushSnapshotToAllPlayers();
        Log.Write(LogLevel.Info, "HudInventoryDemo",
            "REORDERED session=" + session + " first=" + authoritativeItems[0].Id + " second=" + authoritativeItems[1].Id);
    }

    private void OnUserRemoved(UserData data)
    {
        PlayerState state;
        if (!players.TryGetValue(data.User, out state)) return;
        players.Remove(data.User);
        DisposePlayerState(state);
        Log.Write(LogLevel.Info, "HudInventoryDemo", "User removed session=" + data.User + " remainingPlayers=" + players.Count);
    }

    private static void DisposePlayerState(PlayerState state)
    {
        if (state == null || state.Disposed) return;
        state.Disposed = true;
        if (state.ReopenSub != null) { state.ReopenSub.Unsubscribe(); state.ReopenSub = null; }
        if (state.DialogBtnSub != null) { state.DialogBtnSub.Unsubscribe(); state.DialogBtnSub = null; }
        if (state.CoexistPingSub != null) { state.CoexistPingSub.Unsubscribe(); state.CoexistPingSub = null; }
        if (state.DismissSub != null) { state.DismissSub.Unsubscribe(); state.DismissSub = null; }
        if (state.TriggerCmdSub != null) { state.TriggerCmdSub.Unsubscribe(); state.TriggerCmdSub = null; }
        if (state.Inventory != null) state.Inventory.Dispose();
        if (state.QuantityStepper != null) state.QuantityStepper.Dispose();
        if (state.ConfirmDialog != null) state.ConfirmDialog.Dispose();
        if (state.ReopenButton != null) { try { state.ReopenButton.Remove(); } catch (InvalidOperationException) { } }
        if (state.DialogButton != null) { try { state.DialogButton.Remove(); } catch (InvalidOperationException) { } }
        if (state.CoexistLayer != null) { try { state.CoexistLayer.Dispose(); } catch (InvalidOperationException) { } }
        if (state.InventoryLayer != null) { try { state.InventoryLayer.Dispose(); } catch (InvalidOperationException) { } }
    }
}
