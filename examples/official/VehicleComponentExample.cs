/* (C) Linden Research, Inc. All Rights Reserved. */

using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using System;

/// <summary>Example script demonstrating <see cref="VehicleComponent"/> tuning, events, and HUD control.</summary>
public class VehicleComponentExample : SceneObjectScript
{
    private VehicleComponent _vehicle;

    /// <summary>Subscribes to vehicle events, handles water crossings, adjusts torque, and hides the stock driver HUD.</summary>
    public override void Init()
    {
        if (!ObjectPrivate.TryGetFirstComponent<VehicleComponent>(out _vehicle))
        {
            Log.Write("No VehicleComponent on this object.");
            return;
        }

        _vehicle.Subscribe(VehicleEventType.DriverEntered | VehicleEventType.DriverExited |
            VehicleEventType.EnteredWater | VehicleEventType.LeftWater, (VehicleEventData data) =>
        {
            Log.Write($"Vehicle event: {data.EventType} speed={data.Speed:F1} m/s onWater={_vehicle.IsOnWater}");
        });

        // Read the current state on startup too: this object may already be afloat.
        Log.Write($"Vehicle starts on water: {_vehicle.IsOnWater}");

        float baseTorque = _vehicle.GetTunable(VehicleTunable.MaxTorque);
        _vehicle.SetTunable(VehicleTunable.MaxTorque, baseTorque * 1.5f);
        _vehicle.ShowStockHud = false;
    }
}
