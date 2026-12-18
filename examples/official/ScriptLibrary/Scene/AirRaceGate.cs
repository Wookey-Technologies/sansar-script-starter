/* (C) Linden Research, Inc. All Rights Reserved. */

using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using System;

namespace ScriptLibrary
{
    [DisplayName("Air Race Gates")]
    [Tooltip("Attach to a plane. Fly through the three vertical rings in order toward world +Y.")]
    public class AirRaceGate : SceneObjectScript
    {
        // Place three visual rings at these world positions. Leave their openings clear.
        private readonly Vector[] _centres = {
            new Vector(0, 135, 11), new Vector(0, 195, 19), new Vector(0, 255, 27)
        };
        private const float Radius = 10.0f;

        [Tooltip("Launch a new pilot just before the first ring. Leave off for runway starts.")]
        [DefaultValue(false)]
        public readonly bool AirStart;

        [Tooltip("Give each plane a different slot, starting at 0. Slots are 25 m apart along the runway. Leave at -1 to skip launch.")]
        [DefaultValue(-1)]
        public readonly int LaunchSlot;

        [Tooltip("Double Max Thrust once on landing after the first completed lap.")]
        [DefaultValue(false)]
        public readonly bool BoostAfterLap;

        private VehicleComponent _plane;
        private Vector _previous;
        private DateTime _start;
        private int _next, _laps;
        private bool _boosted;

        public override void Init()
        {
            if (!ObjectPrivate.TryGetFirstComponent<VehicleComponent>(out _plane) ||
                _plane.DriveType != VehicleDriveType.FixedWing)
            {
                Log.Write("AirRaceGate needs a fixed-wing vehicle.");
                return;
            }
            _previous = ObjectPrivate.Position;
            _plane.Subscribe(VehicleEventType.DriverEntered | VehicleEventType.DriverExited | VehicleEventType.Landed, OnFlight);
            Timer.Create(TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50), CheckGate);
        }

        private void OnFlight(VehicleEventData data)
        {
            _next = 0;
            _previous = ObjectPrivate.Position;
            if (data.EventType == VehicleEventType.DriverEntered && AirStart && LaunchSlot >= 0 && !_plane.IsAirborne)
            {
                _plane.ResetTo(new Vector(0, 85 - 25f * LaunchSlot, 11), Quaternion.Identity, new Vector(0, 25, 0));
            }
            if (data.EventType == VehicleEventType.Landed && BoostAfterLap && _laps > 0 && !_boosted)
            {
                _boosted = true;
                float thrust = _plane.GetTunable(VehicleTunable.MaxThrust);
                _plane.SetTunable(VehicleTunable.MaxThrust, thrust * 2, result => {
                    if (result.Success) Log.Write("Air race MaxThrust " + _plane.GetTunable(VehicleTunable.MaxThrust));
                });
            }
        }

        private void CheckGate()
        {
            Vector from = _previous;
            Vector to = ObjectPrivate.Position;
            _previous = to;
            Vector ring = _centres[_next];
            if (from.Y >= ring.Y || to.Y < ring.Y || !_plane.IsAirborne ||
                _plane.Driver == null || _plane.Airspeed < 5) return;

            // Intersect the flight segment with the ring so a fast plane can cross between ticks.
            float t = (ring.Y - from.Y) / (to.Y - from.Y);
            float dx = from.X + t * (to.X - from.X) - ring.X;
            float dz = from.Z + t * (to.Z - from.Z) - ring.Z;
            if (dx * dx + dz * dz > Radius * Radius) return;

            DateTime now = DateTime.UtcNow;
            if (_next == 0) _start = now;
            ++_next;
            Log.Write("Air race gate " + _next + " at " + _plane.Airspeed + " m/s");
            if (_next == _centres.Length)
            {
                ++_laps;
                Log.Write("Air race lap " + _laps + " in " + (now - _start).TotalSeconds + " s");
                _next = 0;
            }
        }
    }
}
