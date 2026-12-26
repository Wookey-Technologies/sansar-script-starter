/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

public class ScriptHopsExample : SceneObjectScript
{
    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, data => AttachPlayer(ScenePrivate.FindAgent(data.User)));
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) AttachPlayer(agent);
    }

    private void AttachPlayer(AgentPrivate agent)
    {
        if (agent == null || !agent.Client.SupportsHops) return;

        // Older viewers keep the default direction-to-hop controls.
        if (agent.Client.SupportsHopControlStyle)
            agent.Client.SetHopControlStyle(HopControlStyle.TurnAndJump);

        // Track only the hops and choices this script issued so we never reclaim another script's hop.
        bool ownsHops = false;
        uint expectedForcedFirstTile = 0u;
        uint expectedForcedFinalTile = 0u;
        uint choiceSourceTile = 0u;
        uint choiceUpTile = 0u;
        uint choiceRightTile = 0u;
        uint activeFlightFinalTile = 0u;

        Action<uint> sendChoices = tile =>
        {
            SendChoicesForTile(agent.Client, tile);
            ownsHops = true;
            choiceSourceTile = tile;
            choiceUpTile = tile + 1u;
            choiceRightTile = tile + 10u;
        };

        agent.Client.SubscribeToHop(data =>
        {
            if (!ownsHops) return;

            if (data.Phase == HopPhase.Started)
            {
                bool matchesForced = data.Direction == HopDirection.Forced
                    && expectedForcedFinalTile != 0u
                    && data.TargetTile == expectedForcedFirstTile
                    && data.FinalTile == expectedForcedFinalTile;
                bool matchesChoice = data.SourceTile == choiceSourceTile
                    && ((data.Direction == HopDirection.Up && data.TargetTile == choiceUpTile && data.FinalTile == choiceUpTile)
                        || (data.Direction == HopDirection.Right && data.TargetTile == choiceRightTile && data.FinalTile == choiceRightTile));

                if (!matchesForced && !matchesChoice)
                {
                    // Another script took over hop control on this player; do not take it back.
                    ownsHops = false;
                    expectedForcedFirstTile = 0u;
                    expectedForcedFinalTile = 0u;
                    choiceSourceTile = 0u;
                    activeFlightFinalTile = 0u;
                    return;
                }

                if (matchesForced)
                {
                    expectedForcedFirstTile = 0u;
                    expectedForcedFinalTile = 0u;
                }
                activeFlightFinalTile = data.FinalTile;

                // Started fires once per path; prepare choices for where the whole path ends.
                sendChoices(data.FinalTile);
            }
            else if (data.Phase == HopPhase.Blocked)
            {
                if (data.SourceTile != choiceSourceTile) return;
                Log.Write("Blocked direction " + data.Direction + " at tile " + data.SourceTile);
            }
            else if (data.Phase == HopPhase.Landed)
            {
                if (activeFlightFinalTile == 0u || data.FinalTile != activeFlightFinalTile) return;
                if (data.TargetTile == data.FinalTile) activeFlightFinalTile = 0u;
                if (data.TargetTile == 99u)
                {
                    ownsHops = false;
                    choiceSourceTile = 0u;
                    agent.Client.ClearHops();
                }
            }
            else if (data.Phase == HopPhase.Cancelled)
            {
                bool matchesActive = (activeFlightFinalTile != 0u && data.FinalTile == activeFlightFinalTile)
                    || (expectedForcedFinalTile != 0u && data.FinalTile == expectedForcedFinalTile)
                    || (choiceSourceTile != 0u && data.SourceTile == choiceSourceTile && data.FinalTile == choiceSourceTile);
                if (!matchesActive) return;

                activeFlightFinalTile = 0u;
                expectedForcedFirstTile = 0u;
                expectedForcedFinalTile = 0u;

                // Teleports and local cancellations end hop control and report Cancelled;
                // send choices again here if the player should remain in hop mode.
                Log.Write("Hop cancelled at leg " + data.Leg + " targeting " + data.TargetTile + " (final " + data.FinalTile + ")");
            }
        });

        var launch = new HopPath(
            new HopLeg(1u, new Vector(0.0f, 2.0f, 1.0f), 0.35f, 0.6f),
            new HopLeg(2u, new Vector(0.0f, 6.0f, 2.5f), 0.50f, 1.2f));
        ownsHops = true;
        expectedForcedFirstTile = 1u;
        expectedForcedFinalTile = 2u;
        activeFlightFinalTile = 2u;
        agent.Client.HopTo(launch);
        sendChoices(2u);
    }

    private static void SendChoicesForTile(Client client, uint tile)
    {
        var up = new HopPath(tile + 1u, new Vector(0.0f, 2.0f * (tile + 1u), 0.5f * (tile + 1u)), 0.35f, 0.5f);
        var right = new HopPath { Legs = new[] { new HopLeg { TargetTile = tile + 10u, Target = new Vector(2.0f, 2.0f * tile, 0.5f * tile), Duration = 0.35f, ApexHeight = 0.5f } } };
        client.SetHopChoices(tile, up, null, null, right);
    }
}
