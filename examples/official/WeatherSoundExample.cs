/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */

using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>A storm that builds over a minute and calms again, toggled by clicking this object.</summary>
/// <remarks>Rain sound needs rain falling and thunder needs lightning, so the script drives rain and lightning
/// as well as the weather sound controls. It takes over the scene's rain, lightning and weather sound: calm is a
/// set of explicit targets in this script, not the scene's authored weather, so it works the same whatever the
/// scene was built with. ReleaseToScene shows how to hand everything back to the scene's own settings instead.
/// Everything here is runtime state for this scene instance and is never saved into the scene; Init sets calm
/// again after a restart. Players' Weather volume and Soften loud sounds settings still apply on top.</remarks>
public class WeatherSoundExample : SceneObjectScript
{
    [DefaultValue("Storm")]
    public Interaction StormToggle;

    [DefaultValue(60f)] [Range(0, 3600)] public float BuildSeconds = 60;
    [DefaultValue(30f)] [Range(0, 3600)] public float CalmSeconds = 30;

    private bool stormOn = false;
    // Bumped by every change of direction, so a delayed step from an earlier one can tell it is out of date.
    private int generation = 0;

    public override void Init()
    {
        // Start calm at once, whatever the scene's authored weather is.
        ScenePrivate.SetLightning(new LightningProperties {
            Fields = LightningFields.Enabled | LightningFields.Amount,
            Enabled = false,
            Amount = 0
        }, 0, InterpolationMode.Step);
        FadeToCalm(0);
        StormToggle.Subscribe(OnToggle);
    }

    private void OnToggle(InteractionData data)
    {
        // Each toggle retargets every control from wherever its fade has got to, so clicking mid-fade is fine.
        stormOn = !stormOn;
        int current = ++generation;
        if (stormOn)
        {
            StartStorm();
        }
        else
        {
            FadeToCalm(CalmSeconds);
            // Switch lightning off once its flashes have faded out.
            StartCoroutine(LightningOffLater, current);
        }
    }

    private void StartStorm()
    {
        // Rain itself: weather sound only makes rain sound where rain is falling.
        ScenePrivate.SetPrecipitation(new PrecipitationProperties {
            Fields = PrecipitationFields.All,
            Type = PrecipitationType.Rain,
            Intensity = 1,
            Wind = new Vector(6, 2, 0)
        }, BuildSeconds, InterpolationMode.Smoothstep);

        // Lightning: Enabled switches at once; Amount (how often flashes happen) builds with the storm.
        ScenePrivate.SetLightning(new LightningProperties {
            Fields = LightningFields.Enabled | LightningFields.Amount,
            Enabled = true,
            Amount = 1
        }, BuildSeconds, InterpolationMode.EaseIn);

        // Wind first: a steady 14 m/s surface wind, whatever the scene's own weather wind is doing.
        // Levels are loudness multipliers: 1 is the normal sound, 2 is the most, 0 is silent.
        ScenePrivate.SetWeatherSound(new WeatherSoundProperties {
            Fields = WeatherSoundFields.WindLevel | WeatherSoundFields.SurfaceWind,
            WindLevel = 1.5f,
            SurfaceWindMode = WeatherSurfaceWindMode.Manual,
            SurfaceWindSpeed = 14
        }, BuildSeconds, InterpolationMode.Smoothstep, Report("storm wind"));

        // Rain and thunder louder than normal, on their own schedule. Thunder also arrives a little sooner
        // after each flash than real sound would, which suits a compact world. Changing one control never
        // restarts another control's fade.
        ScenePrivate.SetWeatherSound(new WeatherSoundProperties {
            Fields = WeatherSoundFields.RainLevel | WeatherSoundFields.ThunderLevel | WeatherSoundFields.DelayScale,
            RainLevel = 1.3f,
            ThunderLevel = 1.2f,
            DelayScale = 0.6f
        }, BuildSeconds, InterpolationMode.EaseIn, Report("storm rain and thunder"));
    }

    private void FadeToCalm(float seconds)
    {
        // Explicit calm targets: no rain, no new flashes, still air and normal levels. Each control fades
        // from wherever it has got to. Thunder already on its way still arrives.
        ScenePrivate.SetPrecipitation(new PrecipitationProperties {
            Fields = PrecipitationFields.Intensity,
            Intensity = 0
        }, seconds, InterpolationMode.Smoothstep);
        ScenePrivate.SetLightning(new LightningProperties {
            Fields = LightningFields.Amount,
            Amount = 0
        }, seconds, InterpolationMode.Linear);
        ScenePrivate.SetWeatherSound(new WeatherSoundProperties {
            Fields = WeatherSoundFields.All,
            RainLevel = 1,
            WindLevel = 1,
            ThunderLevel = 1,
            DelayScale = 1,
            SurfaceWindMode = WeatherSurfaceWindMode.Manual,
            SurfaceWindSpeed = 0
        }, seconds, InterpolationMode.Smoothstep, Report("calm"));
    }

    private void LightningOffLater(int expected)
    {
        Wait(TimeSpan.FromSeconds(CalmSeconds));
        // Skip this if the storm was restarted, or control was handed back, while it was calming.
        if (expected == generation)
        {
            ScenePrivate.SetLightning(new LightningProperties {
                Fields = LightningFields.Enabled,
                Enabled = false
            }, 0, InterpolationMode.Step);
        }
    }

    /// <summary>Hands rain, lightning and weather sound back to the scene's own settings.</summary>
    /// <remarks>Not wired to anything here; call it from your own trigger. Clear returns each control to what the
    /// scene was built with, which is calm only if the scene's authored weather is calm.</remarks>
    public void ReleaseToScene()
    {
        stormOn = false;
        ++generation;
        ScenePrivate.ClearWeatherSound(WeatherSoundFields.All, CalmSeconds, InterpolationMode.Smoothstep,
            Report("release sound"));
        ScenePrivate.ClearPrecipitation(PrecipitationFields.All, CalmSeconds, InterpolationMode.Smoothstep);
        ScenePrivate.ClearLightning(LightningFields.All, CalmSeconds, InterpolationMode.Linear);
    }

    private Action<OperationCompleteEvent> Report(string what)
    {
        return complete =>
        {
            // Completion arrives once the server has committed the change and queued it for visitors, not when
            // the fade ends. Changes made in the same server step can reach visitors as one combined update.
            // An invalid request fails as a whole and changes nothing.
            if (!complete.Success)
            {
                Log.Write(what + " refused: " + complete.Message);
                return;
            }
            Log.Write(what + " accepted: " + Describe(ScenePrivate.GetWeatherSoundOverride()));
        };
    }

    private static string Describe(WeatherSoundProperties p)
    {
        // Get returns the targets each fade is heading to, never a value part way through a fade.
        return "held=" + p.Fields + " rain=" + p.RainLevel + " wind=" + p.WindLevel + " thunder=" + p.ThunderLevel
            + " delay=" + p.DelayScale + " surface wind=" + p.SurfaceWindMode
            + (p.SurfaceWindMode == WeatherSurfaceWindMode.Manual ? " " + p.SurfaceWindSpeed + " m/s" : "")
            + " revision=" + p.Revision;
    }
}
