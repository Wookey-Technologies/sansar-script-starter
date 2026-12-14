using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using System;

// Place a scriptable, emissive mesh one metre long on local +Y, with its pivot
// at the muzzle end. Its authored width is preserved; /beam stretches its length
// to the nearest ray hit (or 100 metres). Keep the ray origin ahead of gun collision.
// Collision, children and script positions remain unchanged.
// On an XZ billboard card, /billboard makes width 2x and height 1x (X/Z).
// On a lollipop beam authored one metre along local Z with its pivot at the
// muzzle, /lollipop makes its axial length 10 metres at unit authored scale.
// Scale is about the pivot; a centered pivot grows in both directions.
// Multipliers are finite and in [0.001, 100]. Identity retains camera-facing
// opt-in once SetRenderScale is used. Shadows and debug overlays remain
// transform-based. /beam below is for an ordinary mesh along local +Y.
// Optional material UV scrolling (#4406) can animate the beam without moving it.
public class MeshRenderScaleExample : SceneObjectScript
{
    private MeshComponent Beam;

    public override void Init()
    {
        if (!ObjectPrivate.TryGetFirstComponent(out Beam) || !Beam.IsScriptable)
        {
            Log.Write("MeshRenderScaleExample requires a scriptable beam mesh.");
            return;
        }
        ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);
        Log.Write("MeshRenderScaleExample ready; use /beam, /billboard or /lollipop for the matching mesh.");
    }

    private void OnChat(ChatData data)
    {
        if (data.Message == "/billboard")
        {
            Beam.SetRenderScale(new Vector(2.0f, 1.0f, 1.0f));
            return;
        }
        if (data.Message == "/lollipop")
        {
            Beam.SetRenderScale(new Vector(1.0f, 1.0f, 10.0f));
            return;
        }
        if (data.Message != "/beam") return;
        const float maximum = 100.0f;
        Vector pivot = ObjectPrivate.Position;
        Vector forward = ObjectPrivate.ForwardVector;
        Vector origin = pivot + forward * 0.01f;
        var hits = ScenePrivate.CastRay(origin, pivot + forward * maximum, Sansar.Simulation.ScenePrivate.MaximumCastRayResults);
        float length = maximum;
        foreach (var hit in hits)
        {
            // A render-only beam may still have its authored collider.
            if (hit.ComponentId.ObjectId == ObjectPrivate.ObjectId) continue;
            length = Math.Min(length, (hit.Location - pivot).Length());
        }
        length = Math.Max(0.001f, Math.Min(maximum, length));
        Beam.SetRenderScale(new Vector(1.0f, length, 1.0f), 0.1f, InterpolationMode.Linear,
            result => Log.Write("Beam render scale: " + Beam.GetRenderScale()));
    }
}
