using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Attach to an object with a trigger volume. The scene fades to fog and a lower
// exposure; entering the trigger gives just that agent a brighter exposure.
// Exiting releases that personal field back to the current scene atmosphere.
public class AtmosphereExample : SceneObjectScript
{
    private RigidBodyComponent trigger;

    public override void Init()
    {
        ScenePrivate.SetAtmosphere(new AtmosphereProperties
        {
            Fields = AtmosphereFields.FogColor | AtmosphereFields.GroundFogDensity |
                     AtmosphereFields.GroundFogFalloff | AtmosphereFields.ExposureBias,
            FogColor = new Color(0.6f, 0.7f, 0.8f),
            GroundFogDensity = 0.45f,
            GroundFogFalloff = 0.05f,
            ExposureBias = -0.5f
        }, 5.0f, InterpolationMode.Smoothstep);

        if (ObjectPrivate.TryGetFirstComponent(out trigger) && trigger.IsTriggerVolume())
            trigger.Subscribe(CollisionEventType.Trigger, OnTrigger);
        else
            Log.Write(LogLevel.Warning, "AtmosphereExample requires a trigger volume for the personal override.");
    }

    private void OnTrigger(CollisionData data)
    {
        AgentPrivate agent = ScenePrivate.FindAgent(data.HitComponentId.ObjectId);
        if (agent == null) return;
        AtmosphereFields fields = AtmosphereFields.ExposureBias;
        if ((agent.GetSupportedAtmosphereFields() & fields) != fields) return;

        if (data.Phase == CollisionEventPhase.TriggerEnter)
            agent.SetAtmosphere(new AtmosphereProperties
            {
                Fields = fields,
                ExposureBias = 0.5f
            }, 1.0f, InterpolationMode.Smoothstep);
        else if (data.Phase == CollisionEventPhase.TriggerExit)
            agent.ClearAtmosphere(fields, 1.0f, InterpolationMode.Smoothstep);
    }
}
