/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */

using System;
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

/// <summary>Controls one material's shared UV transform with chat commands.</summary>
/// <remarks>
/// Attach to a scriptable mesh with a scrolling material. Its existing Scroll flags
/// select which textures move; the script does not change those flags. The first
/// supported material is used. A repeating arrow or checker texture makes changes
/// easy to see. Initialization preserves authored scrolling.
/// Use /uv start, ramp, offset, scale, pin, status or authored.
/// A beam can use an emissive mesh scaled along its length and this UV transform
/// to move a texture along the beam without moving its geometry.
/// </remarks>
public class MaterialUvScrollExample : SceneObjectScript
{
    private RenderMaterial material;

    /// <summary>Finds a supported material and registers the chat commands.</summary>
    public override void Init()
    {
        MeshComponent mesh;
        if (!ObjectPrivate.TryGetFirstComponent(out mesh) || !mesh.IsScriptable)
        {
            Log.Write("MaterialUvScrollExample requires a scriptable mesh.");
            return;
        }

        foreach (RenderMaterial candidate in mesh.GetRenderMaterials())
        {
            if (candidate.SupportsUvTransform)
            {
                material = candidate;
                break;
            }
        }
        if (material == null)
        {
            Log.Write("MaterialUvScrollExample found no supported scrolling material.");
            return;
        }

        ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);
        Log.Write("MaterialUvScrollExample ready: /uv start, ramp, offset, scale, pin, status, authored");
        WriteStatus();
    }

    private void WriteStatus()
    {
        MaterialProperties properties = material.GetProperties();
        Log.Write(string.Format("UV mode={0}, speed={1}, offset={2}, scale={3}",
            properties.UvMode, properties.ScrollSpeed, properties.UvOffset, properties.UvScale));
    }

    private void OnChat(ChatData data)
    {
        string[] words = data.Message.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2 || !words[0].Equals("/uv", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Read current values so unrelated material properties are preserved and
        // a retarget begins with the speed/offset/scale evaluated during any ramp.
        MaterialProperties properties = material.GetProperties();
        float duration = 0.0f;
        InterpolationMode curve = InterpolationMode.Linear;
        switch (words[1].ToLowerInvariant())
        {
            case "start":
                properties.UvMode = UvControlMode.Scripted;
                properties.ScrollSpeed = new Vector(0.25f, -0.125f, 0);
                properties.UvOffset = new Vector(0, 0, 0);
                properties.UvScale = new Vector(1, 1, 0);
                break;
            case "ramp":
                properties.UvMode = UvControlMode.Scripted;
                properties.ScrollSpeed = new Vector(-0.5f, 0.25f, 0);
                duration = 8.0f;
                curve = InterpolationMode.Smoothstep;
                break;
            case "offset":
                properties.UvMode = UvControlMode.Scripted;
                properties.UvOffset = new Vector(0.25f, -0.125f, 0);
                duration = 2.0f;
                break;
            case "scale":
                properties.UvMode = UvControlMode.Scripted;
                properties.UvScale = new Vector(-1, 0.5f, 0);
                duration = 3.0f;
                break;
            case "pin":
                properties.UvMode = UvControlMode.Scripted;
                properties.ScrollSpeed = new Vector(0, 0, 0);
                properties.UvScale = new Vector(0, 1, 0);
                break;
            case "authored":
                properties.UvMode = UvControlMode.Authored;
                break;
            case "status":
                WriteStatus();
                return;
            default:
                return;
        }

        // Speed interpolation integrates velocity, preserving phase even when
        // /uv ramp is sent again before the previous transition completes.
        material.SetProperties(properties, duration, curve);
        Log.Write("UV command accepted: " + words[1].ToLowerInvariant());
    }
}
