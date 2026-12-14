/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */

using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Click to roll in a storm and raise the tide, then click again to release the settings.</summary>
/// <remarks>Enable water in the editor first. Put this object offshore to log the height of the waves.
/// The tide and the storm have separate schedules. Clicking again during either fade starts a release
/// from the current values. GetWaterAt samples the moving surface. GetWaterOverride reads the targets.</remarks>
public class WaterExample : SceneObjectScript
{
    [DefaultValue("Toggle storm tide")]
    public Interaction StormTide;

    private const WaterFields StormFields = WaterFields.WavesMode | WaterFields.SeaState |
        WaterFields.SwellHeight | WaterFields.SwellLength | WaterFields.Foam | WaterFields.ShoreFoam | WaterFields.Turbidity;
    private bool storm;

    public override void Init()
    {
        StormTide.Subscribe(Toggle);
        Timer.Create(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), SampleAtObject);
    }

    private void Toggle(InteractionData data)
    {
        storm = !storm;
        if (storm)
        {
            ScenePrivate.SetWater(new WaterProperties {
                Fields = StormFields, WavesMode = WaterWavesMode.Set, SeaState = 9,
                SwellHeight = 2.5f, SwellLength = 200, Foam = 1.3f, ShoreFoam = 1.5f, Turbidity = 0.6f
            }, 120, InterpolationMode.Smoothstep, Report);
            float start = ScenePrivate.GetWaterOverride().SeaLevel;
            ScenePrivate.SetWater(new WaterProperties {
                Fields = WaterFields.SeaLevel, SeaLevel = Math.Min(8000f, start + 1.2f)
            }, 60, InterpolationMode.Smoothstep, Report);
        }
        else
        {
            ScenePrivate.ClearWater(StormFields | WaterFields.SeaLevel, 40, InterpolationMode.Smoothstep, Report);
        }
    }

    private void SampleAtObject()
    {
        Vector position = ObjectPrivate.Position;
        WaterSample sample = ScenePrivate.GetWaterAt(position);
        if (sample.HasWater)
        {
            Log.Write("Water Z " + sample.SurfaceHeight + " m, depth " + sample.Depth +
                " m, normal " + sample.Normal + ", underwater " + sample.IsUnderwater);
        }
    }

    private void Report(OperationCompleteEvent complete)
    {
        if (complete.Success)
        {
            WaterProperties targets = ScenePrivate.GetWaterOverride();
            Log.Write("Water revision " + targets.Revision + ", tide target Z " + targets.SeaLevel);
        }
        else
        {
            Log.Write("Water change refused. " + complete.Message);
        }
    }
}
