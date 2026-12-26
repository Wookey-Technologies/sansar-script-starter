/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Asks CombatNpcArenaExample to fire along the holder's facing on PrimaryAction.</summary>
/// <remarks>Attach to a dynamic object with a rigid body. Place one CombatNpcArenaExample in the scene.</remarks>
public class CombatNpcWeaponExample : SceneObjectScript
{
    public class Shot : Reflective
    {
        public ObjectId Weapon { get; set; }
    }

    private IEventSubscription trigger;

    public override void Init()
    {
        RigidBodyComponent body;
        if (!ObjectPrivate.TryGetFirstComponent(out body)) return;
        if (!body.GetCanGrab()) body.SetCanGrab(true);
        body.SubscribeToHeldObject(HeldObjectEventType.Grab, data => Equip(data.HeldObjectInfo));
        body.SubscribeToHeldObject(HeldObjectEventType.Release, data => Unequip());
        var held = body.GetHeldObjectInfo();
        if (held.IsHeld) Equip(held);
    }

    private void Equip(HeldObjectInfo held)
    {
        Unequip();
        var agent = ScenePrivate.FindAgent(held.SessionId);
        trigger = agent.Client.SubscribeToCommand("PrimaryAction", CommandAction.Pressed,
            command => PostScriptEvent("npc-weapon-fire", new Shot { Weapon = ObjectPrivate.ObjectId }), null);
    }

    private void Unequip()
    {
        if (trigger != null) trigger.Unsubscribe();
        trigger = null;
    }
}
