/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>A turret that fires native combat projectiles at target objects.</summary>
/// <remarks>
/// Put this script on the turret object and add up to 64 scene objects to Targets.
/// Targets must have a collider: the Targets list holds each object's rigid body, so an
/// object without collision shapes can't be added (or arrives empty and is skipped).
/// Each target gets 100 health and a 0.5 metre hit sphere. Every hit removes Damage
/// health. A defeated target stops taking hits and comes back with full health after
/// RespawnSeconds. Hits, defeats and respawns are announced to everyone in the scene,
/// summarised in at most one chat message per volley because scene chat is throttled.
/// </remarks>
public class CombatTurretExample : SceneObjectScript
{
    [Tooltip("Objects to shoot at, up to 64. Each needs a collider. Each one gets a 0.5 metre hit sphere.")]
    public List<RigidBodyComponent> Targets;

    [Tooltip("Health removed by each hit. Targets start with 100 health.")]
    [DefaultValue(25.0f)]
    [Range(1.0f, 100.0f)]
    public float Damage;

    [Tooltip("Seconds between volleys.")]
    [DefaultValue(1.0f)]
    [Range(0.2f, 10.0f)]
    public float FireInterval;

    [Tooltip("Seconds before a defeated target comes back with full health.")]
    [DefaultValue(5.0f)]
    [Range(0.0f, 60.0f)]
    public float RespawnSeconds;

    // The turret fires from, and each hit sphere sits, this far above the object's origin,
    // so shots between objects standing on the same floor do not graze it.
    private const float AimHeight = 0.5f;
    private const float ProjectileSpeed = 40.0f;

    private CombatArena arena;
    private CombatEffectKey hitEffect;
    private CombatAttributeKey health;
    private CombatProjectileStyleKey tracer;
    private RigidBodyComponent[] bodies; // one per target, in Targets order
    private TargetId[] targets;          // the current life of each target; respawn replaces it
    private bool[] registered;           // false if the engine refused this target
    private bool[] defeated;

    // Chat is throttled, so events are collected here and sent as one line per volley.
    private readonly List<int> hitSinceVolley = new List<int>();
    private string eventsSinceVolley = "";

    public override void Init()
    {
        // The editor stores each object as its rigid body; an unset row, or an object
        // without a collider, arrives as null.
        bodies = Targets == null ? new RigidBodyComponent[0] : Targets.FindAll(body => body != null).ToArray();
        int skipped = (Targets == null ? 0 : Targets.Count) - bodies.Length;
        if (skipped > 0)
        {
            Log.Write(LogLevel.Warning, "CombatTurretExample: skipped " + skipped + " empty Targets entries. Targets need a collider.");
        }
        if (bodies.Length == 0)
        {
            Log.Write(LogLevel.Warning, "CombatTurretExample: add at least one object with a collider to Targets.");
            return;
        }

        arena = ScenePrivate.Combat.CreateArena("turret-example");
        if (arena.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Error, "Combat is unavailable: " + arena.Code);
            return;
        }

        // Health runs from 0 to 100 and starts full. A target is defeated at 0.
        health = arena.DefineAttribute(CombatAttributeDefinition.Create("health", minimum: 0, maximum: 100, initial: 100));
        CombatSchemaKey schema = arena.DefineSchema(new CombatSchemaDefinition {
            Name = "target",
            Attributes = new[] { health },
            DeathAttribute = health,
            DeathAction = CombatDeathAction.DisableTarget // defeated targets stop taking hits
        });

        // The engine applies this effect itself when a projectile touches a hit sphere.
        hitEffect = arena.DefineEffect(CombatEffectDefinition.Instant("hit", CombatEffectOp.Flat(health, -Damage)));

        // Tracer look: linear RGBA colour, full width in metres and trail length in seconds.
        tracer = arena.DefineProjectileStyle(new CombatProjectileStyleDefinition {
            Color = new Color(1.0f, 0.35f, 0.1f, 1.0f), WidthMetres = 0.03f, TrailSeconds = 0.05f, Intensity = 4.0f
        });

        if (!schema.IsValid || !hitEffect.IsValid)
        {
            Log.Write(LogLevel.Error, "Combat definitions rejected: " + schema.Code + "/" + hitEffect.Code);
            return;
        }

        CombatVolumeDefinition hitSphere = CombatVolumeDefinition.Sphere(0.5f);
        hitSphere.LocalPosition = new Vector(0, 0, AimHeight);

        var roots = new ObjectId[bodies.Length];
        for (int i = 0; i < roots.Length; ++i)
        {
            roots[i] = bodies[i].ComponentId.ObjectId;
        }
        CombatRegistration registration = arena.RegisterTargets(roots, new[] { hitSphere }, schema, team: 1);
        targets = registration.Targets;
        registered = new bool[targets.Length];
        defeated = new bool[targets.Length];

        // Each row has its own result; skip rows the engine refused, such as the same object twice.
        int accepted = 0;
        for (int i = 0; i < targets.Length; ++i)
        {
            registered[i] = registration.Codes[i] == CombatCode.Ok;
            if (registered[i])
            {
                ++accepted;
            }
            else
            {
                Log.Write(LogLevel.Warning, "CombatTurretExample: target " + (i + 1) + " skipped: " + registration.Codes[i]);
            }
        }
        if (accepted == 0)
        {
            Log.Write(LogLevel.Error, "Target registration rejected: " + registration.Code);
            return;
        }

        // Hits and defeats arrive in batches; the script never runs per projectile.
        arena.BatchReady += OnCombatBatch;
        StartCoroutine(FireLoop);
    }

    private void FireLoop()
    {
        // Definitions and registrations take effect at the next combat step.
        Wait(0.1);
        while (true)
        {
            AnnounceVolleyResults();
            FireVolley();
            Wait(FireInterval);
        }
    }

    private void FireVolley()
    {
        Vector muzzle = ObjectPrivate.Position + new Vector(0, 0, AimHeight);
        var launches = new List<CombatProjectileLaunch>();
        for (int i = 0; i < bodies.Length; ++i)
        {
            if (!registered[i] || defeated[i])
            {
                continue;
            }
            Vector toTarget = bodies[i].GetPosition() + new Vector(0, 0, AimHeight) - muzzle;
            float distance = toTarget.Length();
            if (distance < 0.01f)
            {
                continue;
            }
            CombatProjectileLaunch launch = CombatProjectileLaunch.Create(muzzle, toTarget * (ProjectileSpeed / distance),
                radiusMetres: 0.05f, lifetimeSeconds: 3, application: CombatApplication.ForEffect(hitEffect));
            launch.PresentationStyleId = tracer.PresentationStyleId;
            launch.IgnoreObject = ObjectPrivate.ObjectId; // don't hit the turret itself
            launch.Tag = i;                               // returned on the hit record
            launches.Add(launch);
        }
        if (launches.Count == 0)
        {
            return;
        }
        CombatProjectileLaunchResult result = arena.LaunchProjectiles(launches.ToArray());
        if (result.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Warning, "Volley rejected: " + result.Code);
        }
    }

    private void OnCombatBatch()
    {
        CombatBatch batch = arena.Drain();
        foreach (CombatRecord record in batch.Records)
        {
            if (record.Kind == CombatRecordKind.ProjectileHit)
            {
                int index = IndexOf(record.Target);
                if (index >= 0 && !hitSinceVolley.Contains(index))
                {
                    hitSinceVolley.Add(index);
                }
            }
            else if (record.Kind == CombatRecordKind.Death)
            {
                int index = IndexOf(record.Target);
                if (index >= 0 && !defeated[index])
                {
                    defeated[index] = true;
                    eventsSinceVolley += " Target " + (index + 1) + " defeated!";
                    StartCoroutine(() => Respawn(index));
                }
            }
            else if (record.Kind == CombatRecordKind.CommandRejected || record.Kind == CombatRecordKind.EffectRejected)
            {
                Log.Write(LogLevel.Warning, "Combat rejected: " + record.Kind + " " + record.Code);
            }
        }
    }

    // Sends everything since the previous volley as a single chat message.
    private void AnnounceVolleyResults()
    {
        string message = "";
        var alive = hitSinceVolley.FindAll(index => !defeated[index]);
        hitSinceVolley.Clear();
        if (alive.Count > 0)
        {
            var lives = new TargetId[alive.Count];
            for (int i = 0; i < lives.Length; ++i)
            {
                lives[i] = targets[alive[i]];
            }
            CombatAttributeResult read = arena.ReadAttributes(lives, health);
            if (read.Code == CombatCode.Ok)
            {
                message = "Hit!";
                for (int i = 0; i < lives.Length; ++i)
                {
                    message += " Target " + (alive[i] + 1) + ": " + read.Get(i, health).Current + " health.";
                }
            }
        }
        message += eventsSinceVolley;
        eventsSinceVolley = "";
        if (message.Length > 0)
        {
            ScenePrivate.Chat.MessageAllUsers(message.Trim());
        }
    }

    private void Respawn(int index)
    {
        Wait(RespawnSeconds);
        // Reset gives the target a new life with full health and turns its hit sphere back on.
        CombatRegistration reset = arena.Reset(new[] { targets[index] });
        if (reset.Code != CombatCode.Ok)
        {
            Log.Write(LogLevel.Warning, "Respawn rejected: " + reset.Code);
            return;
        }
        targets[index] = reset.Targets[0];
        defeated[index] = false;
        eventsSinceVolley += " Target " + (index + 1) + " is back.";
    }

    private int IndexOf(TargetId target)
    {
        for (int i = 0; i < targets.Length; ++i)
        {
            if (registered[i] && targets[i].Value == target.Value)
            {
                return i;
            }
        }
        return -1;
    }
}
