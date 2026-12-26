/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Demonstrates a regenerating shield attribute and status-gated barrier using schema shield routes.</summary>
/// <remarks>
/// Put this script on any object in the scene. It defines a health attribute and a regenerating shield
/// attribute, routes physical damage through the shield unconditionally, and routes magic damage through
/// the shield only while a temporary arcane-barrier status flag is active. Overflow damage spills into health.
/// </remarks>
public class CombatShieldExample : SceneObjectScript
{
    [Tooltip("Maximum shield capacity.")]
    [DefaultValue(50.0f)]
    [Range(1.0f, 500.0f)]
    public float ShieldCapacity;

    [Tooltip("Shield regeneration per second.")]
    [DefaultValue(5.0f)]
    [Range(0.0f, 100.0f)]
    public float ShieldRegen;

    private const ulong ArcaneBarrierFlag = 1UL << 0;

    private CombatArena arena;
    private CombatAttributeKey health;
    private CombatAttributeKey shield;
    private CombatEffectKey physicalHit;
    private CombatEffectKey magicHit;
    private CombatEffectKey barrierBuff;
    private TargetId target;

    public override void Init()
    {
        arena = ScenePrivate.Combat.CreateArena("shield-example");
        if (arena.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Combat unavailable: " + arena.Code);
            return;
        }

        CombatChannelKey physical = arena.DefineChannel("physical");
        CombatChannelKey magic = arena.DefineChannel("magic");

        health = arena.DefineAttribute(CombatAttributeDefinition.Create("health", 0, 100, 100));
        shield = arena.DefineAttribute(CombatAttributeDefinition.Create("shield", 0, ShieldCapacity, ShieldCapacity, ShieldRegen));

        // Physical damage always drains shield first; magic damage only drains shield while ArcaneBarrierFlag is active.
        CombatSchemaKey schema = arena.DefineSchema(new CombatSchemaDefinition
        {
            Name = "shielded-unit",
            Attributes = new[] { health, shield },
            ShieldRoutes = new[]
            {
                CombatShieldRoute.Create(physical, health, shield),
                CombatShieldRoute.Create(magic, health, shield, ArcaneBarrierFlag)
            },
            DeathAttribute = health
        });

        physicalHit = arena.DefineEffect(CombatEffectDefinition.Instant("slash", CombatEffectOp.Flat(health, -35.0f, physical)));
        magicHit = arena.DefineEffect(CombatEffectDefinition.Instant("bolt", CombatEffectOp.Flat(health, -30.0f, magic)));

        CombatEffectDefinition barrierDef = CombatEffectDefinition.Modifier("arcane-barrier", 5.0);
        barrierDef.Flags = ArcaneBarrierFlag;
        barrierDef.Stacking = CombatStacking.Refresh;
        barrierBuff = arena.DefineEffect(barrierDef);

        CombatRegistration reg = arena.BindTargets(new[] { ObjectPrivate.ObjectId }, schema, team: 1);
        if (reg.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Target bind failed: " + reg.Code);
            return;
        }
        target = reg.Targets[0];

        StartCoroutine(DemonstrateShield);
    }

    private void DemonstrateShield()
    {
        Wait(0.1);

        // 1. Physical hit of 35 drains shield from 50 to 15; health stays at 100.
        arena.ApplyEffect(new[] { target }, physicalHit);
        Wait(0.1);
        LogState("After 35 physical damage");

        // 2. Activate arcane barrier, then take 30 magic damage: 15 absorbed by shield, 15 spills to health (85).
        arena.ApplyEffect(new[] { target }, barrierBuff);
        arena.ApplyEffect(new[] { target }, magicHit);
        Wait(0.1);
        LogState("After 30 magic damage with barrier (overflow into health)");
    }

    private void LogState(string label)
    {
        CombatAttributeResult read = arena.ReadAttributes(new[] { target }, health, shield);
        if (read.Code == CombatCode.Ok)
        {
            float hp = read.Get(0, health).Current;
            float sh = read.Get(0, shield).Current;
            Log.Write(LogLevel.Info, label + ": health=" + hp + ", shield=" + sh);
        }
    }
}
