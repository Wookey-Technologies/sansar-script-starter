/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Creates a chilling aura zone that follows this object and slows nearby targets via CharacterSpeed bindings.</summary>
/// <remarks>
/// Put this script on a moving caster object and assign objects with colliders to Targets (or let visiting
/// avatars be registered automatically on join). Every PeriodSeconds the zone refreshes a speed modifier
/// on targets inside RadiusMetres. When the zone expires or is removed, a ZoneEnded record arrives in Drain.
/// </remarks>
public class CombatSlowZoneExample : SceneObjectScript
{
    [Tooltip("Optional target objects with colliders to include in the slow zone arena.")]
    public List<RigidBodyComponent> Targets;

    [Tooltip("Radius of the following slow zone in metres.")]
    [DefaultValue(4.0f)]
    [Range(0.5f, 20.0f)]
    public float RadiusMetres;

    [Tooltip("Seconds between periodic aura ticks.")]
    [DefaultValue(0.25f)]
    [Range(0.05f, 5.0f)]
    public float PeriodSeconds;

    [Tooltip("Seconds each aura lasts before expiring.")]
    [DefaultValue(10.0f)]
    [Range(1.0f, 120.0f)]
    public float LifetimeSeconds;

    private CombatArena arena;
    private CombatSchemaKey schema;
    private CombatEffectKey slowEffect;
    private TargetId caster;
    private CombatZoneId activeZone;

    public override void Init()
    {
        arena = ScenePrivate.Combat.CreateArena("slow-zone-example");
        if (arena.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Combat unavailable: " + arena.Code);
            return;
        }

        // Speed starts at 1.0 (100% movement speed) and is bound to CharacterSpeed.
        CombatAttributeKey speed = arena.DefineAttribute(CombatAttributeDefinition.Create("speed", 0.0f, 4.0f, 1.0f));
        schema = arena.DefineSchema(new CombatSchemaDefinition
        {
            Name = "runner",
            Attributes = new[] { speed }
        });

        CombatCode bindCode = arena.DefineEngineBindings(new CombatEngineBindingDefinition
        {
            SpeedAttribute = speed,
            SpeedMin = 0.0f,
            SpeedMax = 4.0f
        });
        if (bindCode != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Engine bindings rejected: " + bindCode);
            return;
        }

        // Reduce Effective speed by 50% for 1 second, refreshing on each aura tick.
        CombatEffectDefinition slowDef = CombatEffectDefinition.Modifier("chill", 1.0, CombatEffectOp.PercentCurrent(speed, -0.50f));
        slowDef.Stacking = CombatStacking.Refresh;
        slowEffect = arena.DefineEffect(slowDef);

        // Register this object as the team-0 follow anchor.
        CombatRegistration casterReg = arena.BindTargets(new[] { ObjectPrivate.ObjectId }, schema, team: 0);
        if (casterReg.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Caster bind failed: " + casterReg.Code);
            return;
        }
        caster = casterReg.Targets[0];

        // Register any configured scene objects on team 1.
        RigidBodyComponent[] bodies = Targets == null ? new RigidBodyComponent[0] : Targets.FindAll(b => b != null).ToArray();
        if (bodies.Length > 0)
        {
            var roots = new ObjectId[bodies.Length];
            for (int i = 0; i < roots.Length; ++i)
            {
                roots[i] = bodies[i].ComponentId.ObjectId;
            }
            arena.RegisterTargets(roots, new[] { CombatVolumeDefinition.Sphere(0.5f) }, schema, team: 1);
        }

        // Also register players who join the scene so the zone slows their CharacterSpeed.
        ScenePrivate.User.Subscribe(User.AddUser, OnAddUser);

        arena.BatchReady += OnCombatBatch;
        StartCoroutine(RunAura);
    }

    private void OnAddUser(UserData data)
    {
        CombatVolumeDefinition body = CombatVolumeDefinition.Capsule(new Vector(0, 0, 0.3f), new Vector(0, 0, 1.5f), 0.35f);
        arena.RegisterTargets(new[] { data.User }, new[] { body }, schema, team: 1);
    }

    private void RunAura()
    {
        Wait(0.1);
        CombatZoneDefinition zoneDef = CombatZoneDefinition.Sphere(
            position: new Vector(0, 0, 0.5f),
            radius: RadiusMetres,
            periodSeconds: PeriodSeconds,
            lifetimeSeconds: LifetimeSeconds,
            application: CombatApplication.ForEffect(slowEffect, source: caster),
            followAnchor: caster);
        zoneDef.TickOnSpawn = true;

        activeZone = arena.CreateZone(zoneDef);
        if (!activeZone.IsValid)
        {
            Log.Write(LogLevel.Error, "Zone creation failed: " + activeZone.Code);
            return;
        }

        Wait(0.1);
        CombatZoneSnapshot snap = arena.ReadZone(activeZone);
        if (snap.Code == CombatCode.Ok)
        {
            Log.Write(LogLevel.Info, "Slow zone active at " + snap.WorldPosition + " (ticks=" + snap.TickCount + ").");
        }
    }

    private void OnCombatBatch()
    {
        CombatBatch batch = arena.Drain();
        foreach (CombatRecord record in batch.Records)
        {
            if (record.Kind == CombatRecordKind.ZoneEnded)
            {
                Log.Write(LogLevel.Info, "Slow zone ended: reason=" + record.ZoneEnd + ", id=" + record.Zone.Value);
            }
        }
    }
}
