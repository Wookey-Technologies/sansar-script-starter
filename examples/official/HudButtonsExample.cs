/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Private Ready/Leave and a script-controlled Selected vote with a shared count.</summary>
/// <remarks>Press F7 for the desktop cursor; VR uses the native ray surface. Clicks request an action; the script validates player and round state.
/// ScriptLibrary.Hud.ButtonRow/ButtonMenu provide equal fixed-size groups; ForEveryPlayer manages private layers for all players.</remarks>
public class HudButtonsExample : SceneObjectScript
{
    private sealed class Player { internal HudLayer Layer; internal HudButton Ready, Leave, Vote; internal HudStack Actions; internal bool IsReady, Voted; }
    private readonly Dictionary<SessionId, Player> players = new Dictionary<SessionId, Player>();
    private int votes;
    public override void Init()
    {
        ScenePrivate.Hud.SetTheme(HudTheme.Fantasy); // Also applies to future private layers.
        ScenePrivate.User.Subscribe(User.AddUser, data => Add(ScenePrivate.FindAgent(data.User)));
        ScenePrivate.User.Subscribe(User.RemoveUser, data => Remove(data.User));
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) Add(agent);
    }
    private void Add(AgentPrivate agent)
    {
        if (agent == null || !agent.IsValid || players.ContainsKey(agent.AgentInfo.SessionId)) return;
        SessionId session = agent.AgentInfo.SessionId;
        var player = new Player { Layer=agent.Client.UI.Hud.CreateLayer("round-buttons") };
        players.Add(session, player);
        try
        {
            player.Actions = player.Layer.CreateStack(); player.Actions.Visible = true;
            player.Ready = Create(player.Layer, player.Actions, "Ready", 0, HudButtonStyle.Primary);
            player.Ready.Icon = "play"; player.Ready.Shortcut = HudShortcut.Action1;
            player.Ready.Tooltip = "Mark yourself ready for the next round";
            player.Leave = Create(player.Layer, player.Actions, "Leave", 1, HudButtonStyle.Caution);
            player.Vote = Create(player.Layer, player.Actions, "Vote (" + votes + ")", 2, HudButtonStyle.Secondary);
            player.Leave.Icon = "leave"; player.Leave.Shortcut = HudShortcut.Action2;
            player.Vote.Icon = "hand"; player.Vote.Badge = votes.ToString();
            HudGrid tokens=player.Layer.CreateGrid(new HudLayout { Width=162,Height=76,Anchor=HudAnchor.TopRight,
                Pivot=HudAnchor.TopRight,OffsetX=-24,OffsetY=24,SafeArea=HudSafeArea.PlatformSafe });
            tokens.Columns=2; tokens.Visible=true;
            HudButton token=player.Layer.CreateButton(HudButtonVariant.Slot); token.Parent=tokens; token.Text="Round token";
            token.Tooltip="An editable ordinary Button in a Grid"; token.Icon="shop"; token.Accent=Sansar.Color.Cyan; token.RarityPips=2; token.Cooldown(4); token.Visible=true;
            HudButton empty=player.Layer.CreateButton(HudButtonVariant.Slot); empty.Parent=tokens; empty.ChildOrder=1; empty.Enabled=false; empty.Visible=true;
            token.SubscribeToClick(data => { if (data.SessionId==session && players.ContainsKey(session)) token.Selected=true; });
            player.Ready.SubscribeToClick(data =>
            {
                if (data.SessionId != session || !players.ContainsKey(session) || player.IsReady) return;
                player.IsReady = true; player.Ready.Selected = true; player.Ready.Text = "Ready!";
            });
            player.Leave.SubscribeToClick(data =>
            {
                if (data.SessionId != session || !players.ContainsKey(session)) return;
                player.IsReady = false; player.Ready.Selected = false; player.Ready.Text = "Ready";
            });
            player.Vote.SubscribeToClick(data =>
            {
                if (data.SessionId != session || !players.ContainsKey(session) || !player.IsReady) return;
                player.Voted = !player.Voted; votes += player.Voted ? 1 : -1;
                player.Vote.Selected = player.Voted; UpdateVotes();
            });
        }
        catch { players.Remove(session); player.Layer.Dispose(); throw; }
    }
    private static HudButton Create(HudLayer layer, HudStack stack, string text, int order, HudButtonStyle style)
    {
        HudButton button = layer.CreateButton(new HudLayout { Width=160, Height=44, SafeArea=HudSafeArea.PlatformSafe });
        button.Parent=stack; button.ChildOrder=order; button.Text=text; button.Style=style; button.Visible=true; return button;
    }
    private void UpdateVotes() { foreach (Player player in players.Values) if (player.Vote != null) { player.Vote.Text="Vote (" + votes + ")"; player.Vote.Badge=votes.ToString(); } }
    private void Remove(SessionId session)
    {
        Player player; if (!players.TryGetValue(session, out player)) return;
        players.Remove(session); if (player.Voted) --votes; UpdateVotes();
        // Native private-layer and subscription cleanup accompanies departure.
    }
}

#if HUD_KITS_EXAMPLE
/// <summary>Themed inventory kit example. Define HUD_KITS_EXAMPLE and compile together with ScriptLibrary/HudKits.cs.</summary>
/// <remarks>Each player has independent records, filter, page and selection. The kit only emits requests;
/// this example validates the trusted player and current count before replacing its own authoritative snapshots.</remarks>
public class HudInventoryExample : SceneObjectScript
{
    private sealed class Backpack
    {
        internal ScriptLibrary.Hud.InventoryGrid View;
        internal readonly List<ScriptLibrary.Hud.InventoryItem> Items=new List<ScriptLibrary.Hud.InventoryItem>();
    }
    private readonly Dictionary<SessionId,Backpack> backpacks=new Dictionary<SessionId,Backpack>();
    private ScriptLibrary.Hud.ForEveryPlayer players;
    public override void Init()
    {
        if (players!=null) return;
        ScenePrivate.Hud.SetTheme(HudTheme.Cozy); // Existing and future kit children inherit automatically.
        ScenePrivate.User.Subscribe(User.RemoveUser,data =>
        {
            Backpack pack; if (backpacks.TryGetValue(data.User,out pack)) { backpacks.Remove(data.User); pack.View.Dispose(); }
        });
        players=new ScriptLibrary.Hud.ForEveryPlayer(ScenePrivate,"native-backpack",(agent,layer) =>
        {
            SessionId session=agent.AgentInfo.SessionId;
            var pack=new Backpack { View=new ScriptLibrary.Hud.InventoryGrid(layer) };
            try
            {
                string[] icons={"target","build","box","brush","play","eye","shop","hand","photo","leave"};
                Sansar.Color[] colours={Sansar.Color.Gray,new Sansar.Color(.5f,.78f,.32f),new Sansar.Color(.35f,.65f,1),new Sansar.Color(.72f,.5f,1),new Sansar.Color(1,.77f,.22f)};
                string[] categories={"Gear","Supplies","Quest"};
                for (int i=0;i<31;++i)
                {
                    bool lantern=i==5;
                    pack.Items.Add(new ScriptLibrary.Hud.InventoryItem("item-"+i,lantern ? "Wisp Lantern" : "Adventure item "+(i+1),
                        lantern ? "eye" : icons[i%icons.Length],i%4==0 ? i+2 : 1,colours[i%5],
                        lantern ? "Reveals hidden paths while held.\nLight radius     12 m\nWeight           1.5\nValue            80 coins" : "A collected item.\nValidate game rules before using or dropping.",i%5,categories[i%3]));
                }
                backpacks.Add(session,pack);
                pack.View.UseRequested+=(item,data) => Change(agent,session,pack,item,data,false);
                pack.View.DropRequested+=(item,data) => Change(agent,session,pack,item,data,true);
                Refresh(pack); pack.View.Show();
                // The caller layer remains available for an ordinary reopen button.
                HudButton reopen=layer.CreateButton(); reopen.Text="Backpack"; reopen.Icon="shop"; reopen.Shortcut=HudShortcut.Action1; reopen.Visible=true;
                reopen.SubscribeToClick(data => { if (data.SessionId==session && agent.IsValid && backpacks.ContainsKey(session)) pack.View.Show(); });
            }
            catch { backpacks.Remove(session); pack.View.Dispose(); throw; }
        });
    }
    private void Change(AgentPrivate agent,SessionId session,Backpack pack,ScriptLibrary.Hud.InventoryItem request,HudClickData data,bool drop)
    {
        Backpack current;
        if (data.SessionId!=session || !agent.IsValid || !backpacks.TryGetValue(session,out current) || current!=pack) return;
        for (int i=0;i<pack.Items.Count;++i)
        {
            ScriptLibrary.Hud.InventoryItem item=pack.Items[i];
            if (item.Id!=request.Id || item.Count<1) continue;
            // This is the example's authoritative game rule, outside the kit.
            if (drop || item.Count==1) pack.Items.RemoveAt(i);
            else pack.Items[i]=new ScriptLibrary.Hud.InventoryItem(item.Id,item.Name,item.Icon,item.Count-1,item.RarityColor,item.Description,item.RarityPips,item.Category);
            Refresh(pack); return;
        }
    }
    private static void Refresh(Backpack pack)
    {
        float weight=0; foreach (ScriptLibrary.Hud.InventoryItem item in pack.Items) weight+=item.Count*.25f;
        pack.View.SetItems(pack.Items); pack.View.SetFooter("112 coins     3 gems",weight,50);
    }
}

#endif
