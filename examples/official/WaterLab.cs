/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */

using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Explore world water from local chat. Enable water in the scene before adding this script.</summary>
/// <remarks>Changes apply to everyone in the instance. Reset restores the saved scene settings.
/// Numeric commands use API units. Use a percent sign for clarity, turbidity or milkiness if preferred.</remarks>
public class WaterLab : SceneObjectScript
{
    private const WaterFields LookFields = WaterFields.Tint | WaterFields.Milkiness |
        WaterFields.Clarity | WaterFields.Turbidity;
    private const WaterFields PresetFields = LookFields | WaterFields.WavesMode | WaterFields.SeaState |
        WaterFields.SwellHeight | WaterFields.SwellLength | WaterFields.Fetch | WaterFields.Foam | WaterFields.ShoreFoam | WaterFields.Surf;
    private const float DefaultFade = 2;
    private const float CycleFade = 8;
    private const int CycleStep = 20;
    private const int SheetStep = 25;

    private static readonly string[] Types = { "caribbean-clear", "deep-ocean-blue", "green-coastal",
        "olive-lake", "milky-glacial", "tea-brown-peat" };
    private static readonly string[] Levels = { "crystal", "clear", "moderate", "murky" };
    private static readonly float[] Clarity = { .95f, .75f, .45f, .15f };
    private static readonly float[] Turbidity = { 0, .15f, .40f, .75f };
    private static readonly Color[] Tints = { new Color(1, 1, 1), new Color(.45f, .62f, 1),
        new Color(.65f, .75f, .67f), new Color(.56f, .64f, .32f),
        new Color(.58f, .86f, .82f), new Color(.32f, .15f, .055f) };
    private static readonly float[] Milkiness = { 0, 0, .35f, .26f, .85f, .08f };
    private static readonly string[] Presets = { "follow-weather", "glassy", "tropical-lagoon", "open-sea",
        "north-sea", "storm", "calm-lake" };

    private readonly Random random = new Random();
    private int run;

    public override void Init()
    {
        ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);
        Log.Write("WaterLab ready");
    }

    private void OnChat(ChatData data)
    {
        var words = data.Message.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return;
        var agent = ScenePrivate.FindAgent(data.SourceId);
        if (agent == null) return;
        if (words[0].Equals("/zone", StringComparison.OrdinalIgnoreCase))
        {
            OnZoneChat(agent, words);
            return;
        }
        if (!words[0].Equals("/water", StringComparison.OrdinalIgnoreCase)) return;
        if (words.Length == 1 || words[1].ToLowerInvariant() == "help")
        {
            Help(agent);
            return;
        }

        string command = words[1].ToLowerInvariant();
        switch (command)
        {
            case "preset":
                int preset = Array.IndexOf(Presets, string.Join("-", words, 2, words.Length - 2).ToLowerInvariant());
                if (preset < 0) break;
                Apply(agent, Presets[preset], Preset(preset), DefaultFade);
                return;
            case "look":
                int type = words.Length >= 4 ? Array.IndexOf(Types,
                    string.Join("-", words, 2, words.Length - 3).ToLowerInvariant()) : -1;
                int level = Array.IndexOf(Levels, words[words.Length - 1].ToLowerInvariant());
                if (type < 0 || level < 0) break;
                Apply(agent, Types[type] + " " + Levels[level], GridLook(type, level), DefaultFade);
                return;
            case "cycle":
                if (words.Length != 3) break;
                string toggle = words[2].ToLowerInvariant();
                if (toggle == "on") StartRun(agent, null);
                else if (toggle == "off")
                {
                    ++run;
                    Reply(agent, "cycle off. " + Describe(ScenePrivate.GetWaterOverride()));
                }
                else break;
                return;
            case "sheet":
                if (words.Length != 3) break;
                StartRun(agent, words[2]);
                return;
            case "reset":
                if (words.Length != 2) break;
                ++run;
                ScenePrivate.ClearWater(WaterFields.All, DefaultFade, InterpolationMode.Smoothstep,
                    result => Reply(agent, result.Success ? "reset (2 s). " + Describe(ScenePrivate.GetWaterOverride()) : result.Message));
                return;
            default:
                float fade = DefaultFade;
                if (words.Length < 3 || words.Length > 4 || (words.Length == 4 && !Number(words[3], out fade))) break;
                if (TryField(command, words[2], out WaterProperties patch))
                {
                    Apply(agent, command, patch, fade);
                    return;
                }
                break;
        }
        Reply(agent, "Invalid command or value. Use /water help.");
    }

    private void Apply(AgentPrivate agent, string name, WaterProperties patch, float fade)
    {
        ++run;
        ScenePrivate.SetWater(patch, fade, InterpolationMode.Smoothstep, result =>
        {
            if (!result.Success) Reply(agent, result.Message);
            else Reply(agent, name + " (" + F(fade) + " s). " + Describe(ScenePrivate.GetWaterOverride()));
        });
    }

    private void StartRun(AgentPrivate agent, string sheet)
    {
        int id = ++run;
        ScenePrivate.ClearWater(WaterFields.All, sheet == null ? CycleFade : 0, InterpolationMode.Smoothstep, result =>
        {
            if (id != run) return;
            if (!result.Success)
            {
                Reply(agent, result.Message);
                return;
            }
            Reply(agent, sheet == null ? "cycle on. 8 s fade, 12 s hold." : "sheet " + sheet + ". 25 s per look, fade 0 s.");
            NextLook(id, sheet, 0);
        });
    }

    private void NextLook(int id, string sheet, int index)
    {
        if (id != run) return;
        int count = Types.Length * Levels.Length;
        string mode = sheet == null ? "cycle" : "sheet " + sheet;
        if (sheet != null && index == count)
        {
            Log.Write("WaterLab " + mode + " done");
            return;
        }

        int type = index / Levels.Length;
        int level = index % Levels.Length;
        string name = index < count ? Types[type] + " " + Levels[level] : "random";
        var patch = index < count ? GridLook(type, level) : RandomLook();
        float fade = sheet == null ? CycleFade : 0;
        int hold = sheet == null ? CycleStep : SheetStep;
        string entry = "WaterLab " + mode + " " + (index + 1) + " " + name;
        ScenePrivate.SetWater(patch, fade, InterpolationMode.Smoothstep, result =>
        {
            if (id != run) return;
            if (!result.Success)
            {
                Log.Write(entry + " failed " + result.Message);
                return;
            }
            var targets = ScenePrivate.GetWaterOverride();
            Log.Write(entry + " revision=" + targets.Revision + " fade=" + F(fade) +
                " step=" + hold + " " + Describe(targets));
            Timer.Create(TimeSpan.FromSeconds(hold), () => NextLook(id, sheet, index + 1));
        });
    }

    private static WaterProperties GridLook(int type, int level)
    {
        return new WaterProperties {
            Fields = LookFields, Tint = Tints[type], Milkiness = Milkiness[type],
            Clarity = Clarity[level], Turbidity = Turbidity[level]
        };
    }

    private WaterProperties RandomLook()
    {
        return new WaterProperties {
            Fields = LookFields | WaterFields.WavesMode | WaterFields.SeaState | WaterFields.SwellHeight,
            Tint = new Color(.15f + .85f * Fraction(), .15f + .85f * Fraction(), .15f + .85f * Fraction()),
            Clarity = Fraction(), Turbidity = Fraction(), Milkiness = Fraction(),
            WavesMode = WaterWavesMode.Set, SeaState = 1 + 7 * Fraction(), SwellHeight = 2 * Fraction()
        };
    }

    private float Fraction() => (float)random.NextDouble();

    private static WaterProperties Preset(int index)
    {
        switch (index)
        {
            case 0: return Recipe(3.5f, .6f, 170, .75f, .15f, new Color(1, 1, 1), 0, 250, 1, 1, 1, WaterWavesMode.FollowWeatherWind);
            case 1: return Recipe(.2f, .5f, 210, .8f, .05f, new Color(1, 1, 1), 0, 250, 1, .5f, .35f);
            case 2: return Recipe(2, .2f, 90, .95f, .05f, new Color(1, 1, 1), 0, 250, .6f, .8f, .55f);
            case 3: return Recipe(4.5f, .9f, 170, .75f, .10f, new Color(1, 1, 1), 0, 250, 1, 1, 1);
            case 4: return Recipe(6, 1.5f, 110, .25f, .45f, new Color(.65f, .75f, .67f), .35f, 250, 1.2f, 1.3f, 1.25f);
            case 5: return Recipe(9, 2.5f, 200, .45f, .60f, new Color(1, 1, 1), .1f, 250, 1.3f, 1.5f, 1.45f);
            default: return Recipe(1.5f, 0, 170, .30f, .55f, new Color(.56f, .64f, .32f), .26f, 1.5f, .3f, .3f, 0);
        }
    }

    private static WaterProperties Recipe(float sea, float swell, float length, float clarity, float turbidity,
        Color tint, float milkiness, float fetch, float foam, float shoreFoam, float surf, WaterWavesMode mode = WaterWavesMode.Set)
    {
        return new WaterProperties {
            Fields = PresetFields, WavesMode = mode, SeaState = sea, SwellHeight = swell, SwellLength = length,
            Clarity = clarity, Turbidity = turbidity, Tint = tint, Milkiness = milkiness, Fetch = fetch,
            Foam = foam, ShoreFoam = shoreFoam, Surf = surf
        };
    }

    private static bool TryField(string name, string text, out WaterProperties patch)
    {
        patch = new WaterProperties();
        switch (name)
        {
            case "enabled":
                if (!bool.TryParse(text, out bool enabled)) return false;
                patch.Fields = WaterFields.Enabled; patch.Enabled = enabled; return true;
            case "wavesmode":
                string mode = text.ToLowerInvariant();
                if (mode != "set" && mode != "follow" && mode != "followweatherwind") return false;
                patch.Fields = WaterFields.WavesMode;
                patch.WavesMode = mode == "set" ? WaterWavesMode.Set : WaterWavesMode.FollowWeatherWind;
                return true;
            case "tint":
                var rgb = text.Split(',');
                if (rgb.Length != 3 || !Number(rgb[0], out float r) || !Number(rgb[1], out float g) || !Number(rgb[2], out float b)) return false;
                patch.Fields = WaterFields.Tint; patch.Tint = new Color(r, g, b); return true;
        }

        bool percent = (name == "clarity" || name == "turbidity" || name == "milkiness") && text.EndsWith("%");
        if (!Number(percent ? text.Substring(0, text.Length - 1) : text, out float value)) return false;
        if (percent) value /= 100;
        switch (name)
        {
            case "sealevel": patch.Fields = WaterFields.SeaLevel; patch.SeaLevel = value; break;
            case "seastate": patch.Fields = WaterFields.SeaState; patch.SeaState = value; break;
            case "wavebearing": patch.Fields = WaterFields.WaveBearing; patch.WaveBearing = value; break;
            case "swellheight": patch.Fields = WaterFields.SwellHeight; patch.SwellHeight = value; break;
            case "swelllength": patch.Fields = WaterFields.SwellLength; patch.SwellLength = value; break;
            case "swellbearing": patch.Fields = WaterFields.SwellBearing; patch.SwellBearing = value; break;
            case "choppiness": patch.Fields = WaterFields.Choppiness; patch.Choppiness = value; break;
            case "fetch": patch.Fields = WaterFields.Fetch; patch.Fetch = value; break;
            case "clarity": patch.Fields = WaterFields.Clarity; patch.Clarity = value; break;
            case "turbidity": patch.Fields = WaterFields.Turbidity; patch.Turbidity = value; break;
            case "milkiness": patch.Fields = WaterFields.Milkiness; patch.Milkiness = value; break;
            case "foam": patch.Fields = WaterFields.Foam; patch.Foam = value; break;
            case "shorefoam": patch.Fields = WaterFields.ShoreFoam; patch.ShoreFoam = value; break;
            case "surf": patch.Fields = WaterFields.Surf; patch.Surf = value; break;
            case "wetshore": patch.Fields = WaterFields.WetShore; patch.WetShore = value; break;
            case "caustics": patch.Fields = WaterFields.Caustics; patch.Caustics = value; break;
            case "lightshafts": patch.Fields = WaterFields.LightShafts; patch.LightShafts = value; break;
            case "rainripples": patch.Fields = WaterFields.RainRipples; patch.RainRipples = value; break;
            default: return false;
        }
        return true;
    }

    private static bool Number(string text, out float value) =>
        float.TryParse(text, out value) &&
        !float.IsNaN(value) && !float.IsInfinity(value);

    private static string F(float value) => value.ToString("0.######");

    private static string Describe(WaterProperties water)
    {
        return "enabled=" + water.Enabled + " seaLevel=" + F(water.SeaLevel) + " wavesMode=" + water.WavesMode +
            " seaState=" + F(water.SeaState) + " waveBearing=" + F(water.WaveBearing) +
            " swellHeight=" + F(water.SwellHeight) + " swellLength=" + F(water.SwellLength) + " swellBearing=" + F(water.SwellBearing) +
            " choppiness=" + F(water.Choppiness) + " fetch=" + F(water.Fetch) + " clarity=" + F(water.Clarity) +
            " turbidity=" + F(water.Turbidity) + " tint=" + F(water.Tint.R) + "," + F(water.Tint.G) + "," + F(water.Tint.B) +
            " milkiness=" + F(water.Milkiness) + " foam=" + F(water.Foam) + " shoreFoam=" + F(water.ShoreFoam) + " surf=" + F(water.Surf) +
            " wetShore=" + F(water.WetShore) + " caustics=" + F(water.Caustics) + " lightShafts=" + F(water.LightShafts) +
            " rainRipples=" + F(water.RainRipples);
    }

    private static void Reply(AgentPrivate agent, string text)
    {
        agent.SendChat("Water Lab: " + text);
    }

    private static void Help(AgentPrivate agent)
    {
        Reply(agent, "/water <field> <value> [fadeSeconds], /water preset <name>, /water look <type> <level>, " +
            "/water cycle on|off, /water sheet <run-label>, /water reset, /water help");
        Reply(agent, "/zone list, /zone look [x y [z]], /zone <name> <field> <value> [fadeSeconds], /zone <name> reset [fadeSeconds]");
        Reply(agent, "Fields: enabled (true|false), seaLevel, wavesMode (set|follow), seaState, waveBearing, " +
            "swellHeight, swellLength, swellBearing, choppiness, fetch, clarity, turbidity, tint (r,g,b linear RGB), " +
            "milkiness, foam, shoreFoam, surf, wetShore, caustics, lightShafts, rainRipples. " +
            "Clarity, turbidity and milkiness accept fractions or percentages.");
        Reply(agent, "Presets: " + string.Join(", ", Presets) + ". Types: " + string.Join(", ", Types) +
            ". Levels: " + string.Join(", ", Levels) + ". Use spaces or hyphens in names.");
    }

    private void OnZoneChat(AgentPrivate agent, string[] words)
    {
        if (words.Length == 1 || words[1].Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            Reply(agent, "/zone list, /zone look [x y [z]], /zone <name> <tint|clarity|milkiness|turbidity|foam|shoreFoam|caustics|strength|feather|priority> <value> [fadeSeconds], /zone <name> reset [fadeSeconds]");
            return;
        }
        string sub = words[1].ToLowerInvariant();
        if (sub == "list" && words.Length == 2)
        {
            WaterLookZone[] zones = ScenePrivate.GetWaterLookZones();
            if (zones.Length == 0) { Reply(agent, "No water look zones in scene."); return; }
            for (int i = 0; i < zones.Length; ++i)
            {
                var z = zones[i];
                Reply(agent, "[" + i + "] " + z.Name + " prio=" + z.Priority + " str=" + F(z.Strength) +
                    " size=" + F(z.Size.X) + "x" + F(z.Size.Y) + "x" + F(z.Size.Z) + " feather=" + F(z.Feather) + " fields=" + z.Fields);
            }
            return;
        }
        if (sub == "look" && (words.Length == 2 || words.Length == 4 || words.Length == 5))
        {
            Vector pos = ObjectPrivate.Position;
            string where = "object";
            if (words.Length >= 4)
            {
                float z = 0;
                if (!Number(words[2], out float x) || !Number(words[3], out float y) || (words.Length == 5 && !Number(words[4], out z)))
                {
                    Reply(agent, "Usage: /zone look [x y [z]]");
                    return;
                }
                pos = new Vector(x, y, z);
                where = "(" + F(x) + "," + F(y) + "," + F(z) + ")";
            }
            WaterProperties look = ScenePrivate.GetWaterLookAt(pos);
            if (look.Fields == WaterFields.None) { Reply(agent, "Water inactive."); return; }
            Reply(agent, "look at " + where + ": tint=" + F(look.Tint.R) + "," + F(look.Tint.G) + "," + F(look.Tint.B) +
                " clarity=" + F(look.Clarity) + " milkiness=" + F(look.Milkiness) + " turbidity=" + F(look.Turbidity) +
                " foam=" + F(look.Foam) + " shoreFoam=" + F(look.ShoreFoam) + " caustics=" + F(look.Caustics));
            return;
        }
        string zoneName = words[1];
        if (words.Length >= 3 && words[2].Equals("reset", StringComparison.OrdinalIgnoreCase))
        {
            float fade = DefaultFade;
            if (words.Length == 4 && !Number(words[3], out fade)) { Reply(agent, "Invalid fade seconds."); return; }
            if (words.Length > 4) { Reply(agent, "Usage: /zone <name> reset [fadeSeconds]"); return; }
            ScenePrivate.ClearWaterLookZone(zoneName, WaterLookZoneFields.All, fade, InterpolationMode.Smoothstep,
                r => Reply(agent, r.Success ? "zone '" + zoneName + "' reset (" + F(fade) + " s)." : r.Message));
            return;
        }
        if (words.Length >= 4 && words.Length <= 5)
        {
            float fade = DefaultFade;
            if (words.Length == 5 && !Number(words[4], out fade)) { Reply(agent, "Invalid fade seconds."); return; }
            if (TryZoneField(words[2].ToLowerInvariant(), words[3], out WaterLookZone patch))
            {
                ScenePrivate.SetWaterLookZone(zoneName, patch, fade, InterpolationMode.Smoothstep,
                    r => Reply(agent, r.Success ? "zone '" + zoneName + "' " + words[2] + " (" + F(fade) + " s)." : r.Message));
                return;
            }
        }
        Reply(agent, "Invalid /zone command. Use /zone help.");
    }

    private static bool TryZoneField(string field, string text, out WaterLookZone patch)
    {
        patch = new WaterLookZone();
        if (field == "tint")
        {
            var rgb = text.Split(',');
            if (rgb.Length != 3 || !Number(rgb[0], out float r) || !Number(rgb[1], out float g) || !Number(rgb[2], out float b)) return false;
            patch.Fields = WaterLookZoneFields.Tint; patch.Tint = new Color(r, g, b); return true;
        }
        if (field == "priority")
        {
            if (!int.TryParse(text, out int prio)) return false;
            patch.Fields = WaterLookZoneFields.Priority; patch.Priority = prio; return true;
        }
        bool percent = (field == "clarity" || field == "turbidity" || field == "milkiness") && text.EndsWith("%");
        if (!Number(percent ? text.Substring(0, text.Length - 1) : text, out float value)) return false;
        if (percent) value /= 100;
        switch (field)
        {
            case "clarity": patch.Fields = WaterLookZoneFields.Clarity; patch.Clarity = value; return true;
            case "milkiness": patch.Fields = WaterLookZoneFields.Milkiness; patch.Milkiness = value; return true;
            case "turbidity": patch.Fields = WaterLookZoneFields.Turbidity; patch.Turbidity = value; return true;
            case "foam": patch.Fields = WaterLookZoneFields.Foam; patch.Foam = value; return true;
            case "shorefoam": patch.Fields = WaterLookZoneFields.ShoreFoam; patch.ShoreFoam = value; return true;
            case "caustics": patch.Fields = WaterLookZoneFields.Caustics; patch.Caustics = value; return true;
            case "strength": patch.Fields = WaterLookZoneFields.Strength; patch.Strength = value; return true;
            case "feather": patch.Fields = WaterLookZoneFields.Feather; patch.Feather = value; return true;
            default: return false;
        }
    }
}
