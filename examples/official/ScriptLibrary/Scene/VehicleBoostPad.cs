/* (C) Linden Research, Inc. All Rights Reserved. */

using Sansar.Script;
using Sansar.Simulation;
using System;
using System.Collections.Generic;

namespace ScriptLibrary
{
    /// <summary>
    /// Trigger volume script that temporarily boosts a vehicle's MaxTorque when it drives over the pad.
    /// Attach this script to a trigger-enabled rigid body placed on the track.
    /// </summary>
    [Tooltip("Temporarily increases a vehicle's MaxTorque when it drives through this trigger volume.")]
    [DisplayName("Vehicle Boost Pad")]
    public class VehicleBoostPad : SceneObjectScript
    {
        [Tooltip("Multiplier applied to VehicleTunable.MaxTorque during the boost.")]
        [DefaultValue(2.0f)]
        [DisplayName("Torque Multiplier")]
        public readonly float TorqueMultiplier = 2.0f;

        [Tooltip("Duration of the torque boost in seconds.")]
        [DefaultValue(3.0f)]
        [DisplayName("Boost Duration (s)")]
        public readonly float BoostDurationSeconds = 3.0f;

        private sealed class ActiveBoost
        {
            public float OriginalTorque;
            public int Generation;
        }

        private readonly Dictionary<ComponentId, ActiveBoost> _activeBoosts = new Dictionary<ComponentId, ActiveBoost>();

        public override void Init()
        {
            RigidBodyComponent trigger;
            if (!ObjectPrivate.TryGetFirstComponent<RigidBodyComponent>(out trigger))
            {
                Log.Write(LogLevel.Error, nameof(VehicleBoostPad), "VehicleBoostPad requires a trigger RigidBodyComponent.");
                return;
            }

            trigger.Subscribe(CollisionEventType.Trigger, OnTrigger);
        }

        private void OnTrigger(CollisionData data)
        {
            if (data.Phase != CollisionEventPhase.TriggerEnter || data.HitObject == null)
            {
                return;
            }

            ObjectPrivate hitObject = ScenePrivate.FindObject(data.HitObject.ObjectId);
            if (hitObject == null)
            {
                return;
            }

            VehicleComponent vehicle;
            if (!hitObject.TryGetFirstComponent<VehicleComponent>(out vehicle))
            {
                return;
            }

            StartCoroutine(ApplyBoost, vehicle);
        }

        private void ApplyBoost(VehicleComponent vehicle)
        {
            ComponentId id = vehicle.ComponentId;
            ActiveBoost state;
            if (!_activeBoosts.TryGetValue(id, out state))
            {
                state = new ActiveBoost
                {
                    OriginalTorque = vehicle.GetTunable(VehicleTunable.MaxTorque),
                    Generation = 0
                };
                _activeBoosts[id] = state;
            }

            int gen = ++state.Generation;
            float multiplier = TorqueMultiplier > 0.0f ? TorqueMultiplier : 1.0f;
            float duration = BoostDurationSeconds > 0.0f ? BoostDurationSeconds : 1.0f;

            vehicle.SetTunable(VehicleTunable.MaxTorque, state.OriginalTorque * multiplier);
            Wait(TimeSpan.FromSeconds(duration));

            ActiveBoost current;
            if (_activeBoosts.TryGetValue(id, out current) && current.Generation == gen)
            {
                _activeBoosts.Remove(id);
                if (vehicle.IsValid)
                {
                    vehicle.SetTunable(VehicleTunable.MaxTorque, current.OriginalTorque);
                }
            }
        }
    }
}
