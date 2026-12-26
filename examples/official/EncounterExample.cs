/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Place on a scene object. Gate and music scripts can subscribe to these script events.</summary>
public class EncounterExample : SceneObjectScript
{
    public override void Init()
    {
        ScenePrivate.SubscribeToEncounterChanged(0, OnEncounter);
        // Configure the component's Script Event reward as "forge_defeated".
        SubscribeToScriptEvent(ScriptId.Invalid, "forge_defeated", OnReward);
    }

    private void OnReward(ScriptEventData data)
    {
        var reward = data.Data as EncounterReward;
        if (reward == null) return;
        // Grant this session one token or advance its quest here.
        Log.Write("Reward for " + reward.Participant + " in fight " + reward.Generation);
    }

    private void OnEncounter(EncounterChangedData data)
    {
        if (data.Name != "Forge Sanctum") return;
        switch (data.Change)
        {
            case EncounterChange.Started:
                PostScriptEvent("gate-close");
                break;
            case EncounterChange.PhaseChanged:
                PostScriptEvent("music-phase-" + data.Phase);
                break;
            case EncounterChange.Defeated:
                Log.Write("Victors: " + data.Participants.Length);
                PostScriptEvent("gate-open");
                break;
            case EncounterChange.Reset:
                PostScriptEvent("gate-open");
                break;
        }
    }
}
