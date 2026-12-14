/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>A generic scoreboard with private scores and cooldowns, plus a shared wave and team goal.</summary>
/// <remarks>Chat /score to add points and start your cooldown; /wave announces the next wave to everyone.</remarks>
public class HudExample : SceneObjectScript
{
    private sealed class Player
    {
        internal HudText Score, Cooldown;
        internal int Points;
    }
    private readonly Dictionary<SessionId, Player> players = new Dictionary<SessionId, Player>();
    private HudText wave;
    private HudProgress team;
    private int waveNumber, totalPoints;

    /// <summary>Creates the broadcast scoreboard and registers player/chat events.</summary>
    public override void Init()
    {
        HudLayer shared = ScenePrivate.Hud.CreateLayer("team-scoreboard");
        wave = shared.CreateText(new HudLayout { Anchor=HudAnchor.TopCenter, Pivot=HudAnchor.TopCenter, OffsetY=28, Width=480, Height=56 });
        wave.Alignment=HudAlignment.Center; wave.Weight=HudWeight.Bold; wave.FontSize=40;
        team = shared.CreateProgress(new HudLayout { Anchor=HudAnchor.BottomCenter, Pivot=HudAnchor.BottomCenter, OffsetY=-32, Width=480, Height=24 });
        team.FillColor=Color.Cyan; team.TrackColor=new Color(0.1f,0.1f,0.1f,0.8f); team.Visible=true;
        ScenePrivate.User.Subscribe(User.AddUser, data => AddPlayer(ScenePrivate.FindAgent(data.User)));
        ScenePrivate.User.Subscribe(User.RemoveUser, data => players.Remove(data.User));
        ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) AddPlayer(agent);
    }
    private void AddPlayer(AgentPrivate agent)
    {
        if (agent == null || !agent.IsValid || players.ContainsKey(agent.AgentInfo.SessionId)) return;
        HudLayer personal = agent.Client.UI.Hud.CreateLayer("personal-scoreboard");
        var player = new Player();
        player.Score=personal.CreateText(new HudLayout { OffsetX=24, OffsetY=24, Width=320, Height=40 });
        player.Score.Text="Score 0"; player.Score.Color=Color.White; player.Score.Visible=true;
        player.Cooldown=personal.CreateText(new HudLayout { OffsetX=24, OffsetY=68, Width=320, Height=40 });
        player.Cooldown.Visible=true;
        players.Add(agent.AgentInfo.SessionId,player);
        // Departure and script stop remove native layers automatically.
    }
    private void OnChat(ChatData data)
    {
        AgentPrivate agent=ScenePrivate.FindAgent(data.SourceId);
        if (agent == null || !agent.IsValid) return;
        Player player;
        if (!players.TryGetValue(agent.AgentInfo.SessionId,out player)) return;
        if (data.Message == "/score")
        {
            player.Points+=100; totalPoints+=100;
            player.Score.Text="Score "+player.Points;
            player.Cooldown.Countdown(5,HudTimeFormat.SecondsTenths,"Ready in ","s");
            team.AnimateValue(System.Math.Min(1f,(totalPoints-100)/2000f),System.Math.Min(1f,totalPoints/2000f),0.5);
        }
        else if (data.Message == "/wave")
        {
            wave.Text="Wave "+(++waveNumber); wave.Visible=true;
            wave.FadeOpacity(1,0,3,hideAtEnd:true);
        }
    }
}
