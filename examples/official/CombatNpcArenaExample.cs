/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Shares one health and damage system between visitors and placed combat NPCs.</summary>
/// <remarks>
/// Put one controller on a scene object. Place combat-enabled Hostile game NPCs and a dynamic
/// object with CombatNpcWeaponExample. Grab the weapon, face an NPC and press PrimaryAction.
/// Friendly NPCs share team 0 with players. The platform handles NPC death and respawn.
/// </remarks>
public class CombatNpcArenaExample : SceneObjectScript
{
    public interface Shot
    {
        ObjectId Weapon { get; }
    }

    private readonly Dictionary<SessionId, TargetId> players = new Dictionary<SessionId, TargetId>();
    private CombatArena arena;
    private CombatSchemaKey schema;
    private CombatEffectKey damage;

    public override void Init()
    {
        arena = ScenePrivate.Combat.CreateArena("npc-battle");
        var health = arena.DefineAttribute(CombatAttributeDefinition.Create("health", 0, 100, 100));
        schema = arena.DefineSchema(new CombatSchemaDefinition
        {
            Name = "fighter",
            Attributes = new[] { health },
            DeathAttribute = health,
            DeathAction = CombatDeathAction.DisableTarget
        });
        damage = arena.DefineEffect(CombatEffectDefinition.Instant("damage", CombatEffectOp.Flat(health, -1)));
        var code = arena.IncludeNpcs(new CombatNpcRules { Schema = schema, DamageEffect = damage });
        if (code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "IncludeNpcs failed " + code);
            return;
        }

        arena.BatchReady += OnBatch;
        ScenePrivate.User.Subscribe(User.AddUser, data => Register(data.User));
        ScenePrivate.User.Subscribe(User.RemoveUser, data => players.Remove(data.User));
        foreach (var agent in ScenePrivate.GetAgents()) Register(agent.AgentInfo.SessionId);
        SubscribeToScriptEvent("npc-weapon-fire", Fire);
    }

    private void Register(SessionId user)
    {
        if (players.ContainsKey(user)) return;
        var body = CombatVolumeDefinition.Capsule(new Vector(0, 0, 0.3f), new Vector(0, 0, 1.5f), 0.35f);
        var result = arena.RegisterTargets(new[] { user }, new[] { body }, schema);
        if (result.Code == CombatCode.Ok) players[user] = result.Targets[0];
        else Log.Write(LogLevel.Warning, "Player registration failed " + result.Code);
    }

    private void Fire(ScriptEventData data)
    {
        var shot = data.Data.AsInterface<Shot>();
        if (shot == null) return;
        var weapon = ScenePrivate.FindObject(shot.Weapon);
        RigidBodyComponent body;
        if (weapon == null || !weapon.TryGetFirstComponent(out body)) return;

        // Resolve the wielder and source life here. Only this script writes to the arena.
        var held = body.GetHeldObjectInfo();
        TargetId player;
        if (!held.IsHeld || !players.TryGetValue(held.SessionId, out player)) return;
        var agent = ScenePrivate.FindAgent(held.SessionId);
        var avatar = ScenePrivate.FindObject(agent.AgentInfo.ObjectId);
        var origin = avatar.Position + new Vector(0, 0, 1) + avatar.ForwardVector * 0.4f;
        var query = CombatQuery.All;
        query.StopAtWorld = true;
        arena.CastRay(origin, origin + avatar.ForwardVector * 40, query, CombatApplication.ForEffect(damage, 100, player));
    }

    private bool TryFindPlayer(TargetId target, out SessionId user)
    {
        foreach (var entry in players)
        {
            if (entry.Value.Value != target.Value) continue;
            user = entry.Key;
            return true;
        }
        user = default(SessionId);
        return false;
    }

    private void OnBatch()
    {
        foreach (var record in arena.Drain().Records)
        {
            if (record.Kind != CombatRecordKind.Death) continue;
            Log.Write(LogLevel.Info, "Death target=" + record.Target.Value + " source=" + record.Source.Value);
            SessionId user;
            if (!TryFindPlayer(record.Target, out user)) continue;
            var reset = arena.Reset(new[] { record.Target });
            if (reset.Code == CombatCode.Ok && reset.Targets.Length == 1 && reset.Targets[0].IsValid)
            {
                players[user] = reset.Targets[0];
            }
            else
            {
                players.Remove(user);
                Log.Write(LogLevel.Warning, "Player reset failed " + reset.Code);
            }
        }
    }
}
