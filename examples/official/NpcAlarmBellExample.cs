/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using Sansar.Script;
using Sansar.Simulation;

/// <summary>An alarm bell. Skittish NPCs flee, the others stop and watch.</summary>
/// <remarks>While it rings, routine rows with the world fact condition bell_ringing == true are open. Give a
/// marshal such a row, first in the list, to send them to the bell. Lines can use the same facts, such as
/// <c>=> Marshal: Who rang that? when: $world.bell_ringing</c></remarks>
public class NpcAlarmBellExample : SceneObjectScript
{
    [DefaultValue("Ring the bell")]
    public Interaction Bell;

    [DefaultValue(60f), Range(1f, 200f)]
    public float Radius = 60f;

    [DefaultValue(30f), Range(1f, 120f)]
    public float RingSeconds = 30f;

    private bool ringing;

    public override void Init()
    {
        Bell.Subscribe(data => StartCoroutine(Ring));
        // A line such as "They say the forge is quiet now. when: $world.boss_defeated" opens after the win.
        ScenePrivate.SubscribeToEncounterChanged(0, data =>
        {
            if (data.Change == EncounterChange.Defeated) ScenePrivate.SetWorldFact("boss_defeated", true);
        });
    }

    private void Ring()
    {
        if (ringing) return;
        ringing = true;
        try
        {
            ScenePrivate.SetWorldFact("bell_ringing", true);
            ScenePrivate.RaiseStimulus(NpcStimulus.Alarm, ObjectPrivate.Position, Radius);
            Wait(RingSeconds);
        }
        finally
        {
            // Whatever happens above, the bell stops and can be rung again.
            ScenePrivate.SetWorldFact("bell_ringing", false);
            ringing = false;
        }
    }
}
