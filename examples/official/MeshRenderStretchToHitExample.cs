using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Import a gun with separate rigid body and beam mesh nodes. Set BeamMeshIndex
// to the scriptable beam mesh; author its origin at the muzzle and its tip one
// model unit along +Y. LocalOrigin can instead describe an offset muzzle.
// For a camera-facing beam, author it along +Z (or -Z), enable Lollipop and
// InheritOrientation on every camera-facing part, keep LocalOrigin.X/Y zero,
// and change Axis below to PositiveZ (or NegativeZ). Axial Z offsets work;
// transverse offsets, full billboards and world-Z locks fall back for the whole
// mesh without casting a ray. Ordinary material parts may coexist.
// The body must be grabbable. This cosmetic mode does not calculate damage.
public class MeshRenderStretchToHitExample : SceneObjectScript
{
    public uint BeamMeshIndex = 1;
    private MeshComponent Beam;

    public override void Init()
    {
        RigidBodyComponent body;
        if (!ObjectPrivate.TryGetComponent(BeamMeshIndex, out Beam) || !Beam.IsScriptable ||
            !ObjectPrivate.TryGetFirstComponent(out body))
        {
            Log.Write("Requires a scriptable rigid beam mesh and a grabbable gun body.");
            return;
        }
        body.SubscribeToHeldObject(HeldObjectEventType.Grab, OnPickup);
        body.SubscribeToHeldObject(HeldObjectEventType.Release, OnDrop);
    }

    private void OnPickup(HeldObjectData data)
    {
        // One configuration call per pickup. Clients continuously track the
        // held gun's final muzzle pose and collision contact between script ticks.
        // The gun's own colliders and current holder (including hands) are ignored.
        Beam.SetRenderStretchToHit(new RenderStretchToHitOptions
        {
            Axis = RenderStretchAxis.PositiveY,
            BaseLength = 1.0f,
            MaxLength = 50.0f,
            LocalOrigin = Vector.Zero,
            Avatars = RenderStretchAvatars.IgnoreHoldingAgent,
            NoHit = RenderStretchNoHit.UseMaxLength
        }, result => { if (!result.Success) Log.Write("Beam configuration rejected."); });
    }

    private void OnDrop(HeldObjectData data)
    {
        // Restores the current ordinary script scale and releases the world slot.
        Beam.ClearRenderStretchToHit();
    }
}
