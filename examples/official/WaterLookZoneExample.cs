/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */

using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Click to fade a named water look zone to murky olive, then click again to restore its saved look.</summary>
/// <remarks>Place a Water look zone named "Harbour" in the editor and enable world water before adding this script.
/// Look overrides fade smoothly; ClearWaterLookZone fades back to the saved zone.</remarks>
public class WaterLookZoneExample : SceneObjectScript
{
    [DefaultValue("Harbour")]
    public string ZoneName = "Harbour";

    [DefaultValue("Toggle harbour look")]
    public Interaction ToggleZone;

    private const WaterLookZoneFields MurkyFields =
        WaterLookZoneFields.Tint | WaterLookZoneFields.Clarity | WaterLookZoneFields.Turbidity;
    private bool murky;

    public override void Init()
    {
        ToggleZone.Subscribe(OnToggle);
        WaterLookZone[] zones = ScenePrivate.GetWaterLookZones();
        Log.Write("Water look zones in scene: " + zones.Length);
    }

    private void OnToggle(InteractionData data)
    {
        murky = !murky;
        if (murky)
        {
            ScenePrivate.SetWaterLookZone(ZoneName, new WaterLookZone {
                Fields = MurkyFields,
                Tint = new Color(0.56f, 0.64f, 0.32f),
                Clarity = 0.25f,
                Turbidity = 0.65f
            }, 20, InterpolationMode.Smoothstep, Report);
        }
        else
        {
            ScenePrivate.ClearWaterLookZone(ZoneName, WaterLookZoneFields.All, 20, InterpolationMode.Smoothstep, Report);
        }
    }

    private void Report(OperationCompleteEvent complete)
    {
        if (!complete.Success)
        {
            Log.Write("Water look zone change refused. " + complete.Message);
            return;
        }
        WaterProperties look = ScenePrivate.GetWaterLookAt(ObjectPrivate.Position);
        Log.Write("Look at object: clarity=" + look.Clarity + " turbidity=" + look.Turbidity +
            " tint=(" + look.Tint.R + "," + look.Tint.G + "," + look.Tint.B + ")");
    }
}
