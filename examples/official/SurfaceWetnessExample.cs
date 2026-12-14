using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Minimal W2/W3 composition. The reusable RainWeatherExample also retains
// authored splashes, shelter configuration and isolated atmosphere coupling.
public class SurfaceWetnessExample : SceneObjectScript
{
    [DefaultValue(20f)] [Range(0, 3600)] public float WetSeconds = 20;
    [DefaultValue(180f)] [Range(0, 3600)] public float DrySeconds = 180;
    [DefaultValue(4f)] [Range(0, 3600)] public float RainSeconds = 4;

    public override void Init()
    {
        ScenePrivate.SetSurfaceWetnessRegions(new[] {
            new SurfaceWetnessRegion {
                Center = new Vector(0, 0, 0), HalfExtents = new Vector(20, 20, 2),
                Rotation = new Quaternion(0, 0, 0, 1), Feather = .25f,
                PuddleLevel = 0, PuddleBand = .12f
            }
        });
        StartRain();
    }

    public void StartRain()
    {
        ScenePrivate.SetPrecipitation(new PrecipitationProperties {
            Fields = PrecipitationFields.All, Type = PrecipitationType.Rain,
            Intensity = 1, Wind = Vector.Zero
        }, RainSeconds, InterpolationMode.Smoothstep);
        ScenePrivate.SetSurfaceWetness(new SurfaceWetnessProperties {
            Fields = SurfaceWetnessFields.All & ~SurfaceWetnessFields.RippleStrength,
            Amount = 1, Darkening = .22f, RoughnessScale = .5f, PuddleCoverage = .55f
        }, WetSeconds, InterpolationMode.Smoothstep, complete => {
            if (!complete.Success) Log.Write("Wetness admission failed: " + complete.Message);
            else ScenePrivate.GetSurfaceWetnessOverride(); // committed targets; the fade is still running
        });
        // Replicated/read back in v1; normal-perturbing ripple rendering is disabled.
        ScenePrivate.SetSurfaceWetness(new SurfaceWetnessProperties {
            Fields = SurfaceWetnessFields.RippleStrength, RippleStrength = .6f
        }, RainSeconds, InterpolationMode.Smoothstep);
    }

    // A gameplay event calls this, independently of the Set completion above.
    public void StopRain()
    {
        ScenePrivate.ClearPrecipitation(PrecipitationFields.All, RainSeconds, InterpolationMode.Smoothstep);
        ScenePrivate.ClearSurfaceWetness(SurfaceWetnessFields.RippleStrength, RainSeconds, InterpolationMode.Smoothstep);
        ScenePrivate.ClearSurfaceWetness(SurfaceWetnessFields.Amount, DrySeconds, InterpolationMode.Smoothstep);
    }
}
