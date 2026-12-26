/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System;
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>A melee weapon that sweeps a capsule arc, stuns struck targets via engine gates, and knocks them back.</summary>
/// <remarks>
/// Attach this script to a weapon or hazard object and add target objects with colliders to Targets.
/// Each swing opens a CombatSweepWindow so a target is hit at most once across all segments of the arc,
/// applies damage plus a timed stun status bound to BlockLocomotion, BlockJump and BlockFire, and imparts
/// a radial knockback impulse away from the attacker.
/// </remarks>
public class CombatMeleeStunExample : SceneObjectScript
{
    [Tooltip("Target objects to hit, up to 32. Each needs a collider.")]
    public List<RigidBodyComponent> Targets;

    [Tooltip("Damage dealt on each swing.")]
    [DefaultValue(20.0f)]
    [Range(1.0f, 100.0f)]
    public float Damage;

    [Tooltip("Seconds a struck target remains stunned.")]
    [DefaultValue(1.5f)]
    [Range(0.2f, 10.0f)]
    public float StunSeconds;

    [Tooltip("Knockback magnitude (m/s for characters, N*s for dynamic bodies).")]
    [DefaultValue(6.0f)]
    [Range(0.0f, 50.0f)]
    public float Knockback;

    [Tooltip("Seconds between swings.")]
    [DefaultValue(2.5f)]
    [Range(0.5f, 10.0f)]
    public float SwingInterval;

    private const ulong StunFlag = 1UL << 0;

    private CombatArena arena;
    private CombatBundleKey swingBundle;
    private TargetId attacker;
    private TargetId[] targets;

    public override void Init()
    {
        RigidBodyComponent[] bodies = Targets == null ? new RigidBodyComponent[0] : Targets.FindAll(b => b != null).ToArray();
        if (bodies.Length == 0)
        {
            Log.Write(LogLevel.Warning, "CombatMeleeStunExample: add at least one object with a collider to Targets.");
            return;
        }

        arena = ScenePrivate.Combat.CreateArena("melee-stun-example");
        if (arena.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Combat unavailable: " + arena.Code);
            return;
        }

        CombatAttributeKey health = arena.DefineAttribute(CombatAttributeDefinition.Create("health", 0, 100, 100));
        CombatSchemaKey schema = arena.DefineSchema(new CombatSchemaDefinition
        {
            Name = "fighter",
            Attributes = new[] { health },
            DeathAttribute = health,
            DeathAction = CombatDeathAction.NotifyOnly
        });

        // Map the stun status flag to all three character input gates.
        CombatCode bindCode = arena.DefineEngineBindings(new CombatEngineBindingDefinition
        {
            BlockLocomotion = CombatGateBinding.ByStatusFlags(StunFlag),
            BlockJump = CombatGateBinding.ByStatusFlags(StunFlag),
            BlockFire = CombatGateBinding.ByStatusFlags(StunFlag)
        });
        if (bindCode != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Engine bindings rejected: " + bindCode);
            return;
        }

        CombatEffectKey hitDamage = arena.DefineEffect(CombatEffectDefinition.Instant("melee-hit", CombatEffectOp.Flat(health, -Damage)));
        CombatEffectDefinition stunDef = CombatEffectDefinition.Modifier("stun", StunSeconds);
        stunDef.Flags = StunFlag;
        stunDef.Stacking = CombatStacking.Refresh;
        CombatEffectKey stunEffect = arena.DefineEffect(stunDef);
        swingBundle = arena.DefineBundle("melee-stun-bundle", hitDamage, stunEffect);

        // Bind the weapon object as the team-0 attacker without needing hit volumes.
        CombatRegistration attackerReg = arena.BindTargets(new[] { ObjectPrivate.ObjectId }, schema, team: 0);
        if (attackerReg.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Attacker bind failed: " + attackerReg.Code);
            return;
        }
        attacker = attackerReg.Targets[0];

        var roots = new ObjectId[bodies.Length];
        for (int i = 0; i < roots.Length; ++i)
        {
            roots[i] = bodies[i].ComponentId.ObjectId;
        }
        CombatVolumeDefinition hitSphere = CombatVolumeDefinition.Sphere(0.5f);
        hitSphere.LocalPosition = new Vector(0, 0, 0.5f);
        CombatRegistration reg = arena.RegisterTargets(roots, new[] { hitSphere }, schema, team: 1);
        targets = reg.Targets;

        arena.BatchReady += OnCombatBatch;
        StartCoroutine(SwingLoop);
    }

    private void SwingLoop()
    {
        Wait(0.1);
        while (true)
        {
            PerformSwing();
            Wait(SwingInterval);
        }
    }

    private void PerformSwing()
    {
        Vector origin = ObjectPrivate.Position + new Vector(0, 0, 0.5f);
        Quaternion baseRot = ObjectPrivate.Rotation;

        CombatApplication app = CombatApplication.ForBundle(swingBundle, source: attacker);
        app.Impulse = CombatImpulse.Radial(Knockback);

        // A CombatSweepWindow deduplicates strikes across segments and closes automatically on Dispose.
        using (CombatSweepWindow window = arena.BeginSweepWindow())
        {
            const int segments = 4;
            for (int i = 0; i < segments; ++i)
            {
                float a0 = -0.8f + (1.6f * i / segments);
                float a1 = -0.8f + (1.6f * (i + 1) / segments);
                Quaternion fromRot = baseRot * Quaternion.FromAngleAxis(a0, Vector.ObjectUp);
                Quaternion toRot = baseRot * Quaternion.FromAngleAxis(a1, Vector.ObjectUp);
                window.SweepCapsule(Vector.Zero, new Vector(0, 1.5f, 0), 0.2f, origin, fromRot, origin, toRot, app, stopAtWorld: true);
                Wait(0.02);
            }
        }
    }

    private void OnCombatBatch()
    {
        CombatBatch batch = arena.Drain();
        foreach (CombatRecord record in batch.Records)
        {
            if (record.Kind == CombatRecordKind.StatusApplied)
            {
                CombatEngineBindingSnapshot binding = arena.ReadBinding(record.Target);
                if (binding.Code == CombatCode.Ok && binding.BlocksLocomotion)
                {
                    Log.Write(LogLevel.Info, "Target stunned (gates=" + binding.Gates + ").");
                }
            }
            else if (record.Kind == CombatRecordKind.Death)
            {
                Log.Write(LogLevel.Info, "Target defeated by melee swing.");
            }
        }
    }
}
