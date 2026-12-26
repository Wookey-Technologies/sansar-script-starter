using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Instance startup script. Completion means authoritative commit/queued delivery.
// Rain rendering is supplied by the client; hosted compilation needs the next
// server compiler release. Shelter and weather are runtime instance state.
public class PrecipitationExample : SceneObjectScript
{
    public override void Init()
    {
        ScenePrivate.SetPrecipitationExclusions(new[] {
            new PrecipitationExclusionBox {
                // Cover the occupied space below the roof, from Z=0 to Z=3.
                Center = new Vector(0, 0, 1.5f),
                HalfExtents = new Vector(4, 4, 1.5f),
                Rotation = Quaternion.Identity,
                Feather = 0.25f
            }
        });
        ScenePrivate.SetPrecipitation(new PrecipitationProperties {
            Fields = PrecipitationFields.All,
            Intensity = 0.6f,
            Wind = new Vector(2, 0, 0),
            Type = PrecipitationType.Rain
        }, 4.0f, InterpolationMode.Smoothstep, complete => {
            if (!complete.Success) Log.Write("Precipitation admission failed: " + complete.Message);
            else ScenePrivate.GetPrecipitationOverride(); // exact committed targets, while the fade runs
        });
        // Wind-only writes preserve the intensity schedule. Clear selected
        // fields when the controller releases them, as in StopRain below.
    }

    public void StartSnow()
    {
        // The rain stops at once and snow builds from nothing over eight seconds.
        ScenePrivate.SetPrecipitation(new PrecipitationProperties {
            Fields = PrecipitationFields.Type | PrecipitationFields.Intensity | PrecipitationFields.FlakeSize,
            Type = PrecipitationType.Snow,
            Intensity = 0.7f,
            FlakeSize = 0.8f // 0 is fine flakes, 1 is big clumps
        }, 8.0f, InterpolationMode.Linear);
    }

    public void StopRain()
    {
        ScenePrivate.ClearPrecipitation(PrecipitationFields.All, 2, InterpolationMode.Linear);
        ScenePrivate.SetPrecipitationExclusions(new PrecipitationExclusionBox[0]);
    }
}
