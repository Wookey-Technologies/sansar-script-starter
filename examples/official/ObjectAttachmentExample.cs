using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Put this script on any grabbable gun (or other parent). Choose a single-object
// beam resource with one movable rigid body, or with Movable From Script enabled.
// The beam's authored/script render scale is independent of its attachment pose.
/// <summary>Attach a configurable child object to this parent on pickup, and detach it on drop.</summary>
public class ObjectAttachmentExample : SceneObjectScript
{
    /// <summary>The beam or other object resource to create on first pickup.</summary>
    [Tooltip("Object resource to attach on pickup. Use one object for DestroyChild.")]
    public ClusterResource ChildResource;

    /// <summary>The object index within the child resource.</summary>
    [DefaultValue(0)]
    [Tooltip("Object index in the resource to attach.")]
    public int ChildObjectIndex;

    /// <summary>Parent-local attachment position, in metres.</summary>
    [DefaultValue("<0,0.25,0>")]
    public Vector LocalPosition;

    /// <summary>Parent-local Euler rotation, in degrees.</summary>
    [Tooltip("Local Euler rotation in degrees.")]
    public Vector LocalRotationDegrees;

    /// <summary>Duration of the attachment transition, in seconds.</summary>
    [DefaultValue(0.2)]
    [Range(0, 86400)]
    public double TransitionTimeSeconds;

    /// <summary>Whether parent removal destroys the single-object child cluster.</summary>
    [DefaultValue(false)]
    [Tooltip("Destroy the single-object child when this parent is removed; otherwise detach in place.")]
    public bool DestroyChildWhenParentRemoved;

    /// <summary>Whether dropping the parent transfers its motion to a restored Dynamic child.</summary>
    [DefaultValue(true)]
    public bool InheritVelocityOnDrop;

    private ObjectPrivate child;
    private bool held;
    private bool creating;

    /// <summary>Subscribe to pickup and drop on the parent.</summary>
    public override void Init()
    {
        RigidBodyComponent body;
        if (!ObjectPrivate.TryGetFirstComponent(out body) || ChildResource == null || ChildObjectIndex < 0)
        {
            Log.Write("ObjectAttachmentExample needs a grabbable parent and a child resource.");
            return;
        }
        body.SubscribeToHeldObject(HeldObjectEventType.Grab, data => OnPickup());
        body.SubscribeToHeldObject(HeldObjectEventType.Release, data => {
            held = false;
            if (child != null) child.Detach(InheritVelocityOnDrop, Report);
        });
        if (body.GetHeldObjectInfo().IsHeld) OnPickup();
    }

    private void OnPickup()
    {
        held = true;
        if (child != null) { Attach(); return; }
        if (creating) return;
        creating = true;
        ScenePrivate.CreateCluster(ChildResource, ObjectPrivate.Position, ObjectPrivate.Rotation, Vector.Zero, data => {
            creating = false;
            if (!data.Success) { Report(data); return; }
            if ((uint)ChildObjectIndex >= data.ClusterReference.ObjectPrivateCount)
            {
                Log.Write("ChildObjectIndex is outside the resource's objects.");
                data.ClusterReference.Destroy();
                return;
            }
            child = data.ClusterReference.GetObjectPrivate((uint)ChildObjectIndex);
            // A drop can arrive while the asynchronous resource load is pending.
            if (held) Attach();
        });
    }

    private void Attach()
    {
        var options = new AttachOptions {
            TransitionTimeSeconds = TransitionTimeSeconds,
            ParentRemoved = DestroyChildWhenParentRemoved
                ? AttachmentParentRemovedBehavior.DestroyChild : AttachmentParentRemovedBehavior.DetachInPlace,
            InheritVelocityOnDetach = InheritVelocityOnDrop
        };
        child.AttachTo(ObjectPrivate.ObjectId, LocalPosition,
            Quaternion.FromEulerAngles(LocalRotationDegrees * Mathf.RadiansPerDegree), options, Report);
    }

    private void Report(OperationCompleteEvent result)
    {
        if (!result.Success) Log.Write(result.Message);
    }
}

// Put this script on a beam object with exactly one scriptable rigid mesh.
// Use a single-object impact resource with a movable rigid mesh and a point or
// spot light. Author its +Z axis facing away from the surface.
/// <summary>Keep an impact marker and its light at this beam's client collision end.</summary>
public class StretchEndImpactExample : SceneObjectScript
{
    /// <summary>A single-object impact marker with its own light.</summary>
    public ClusterResource ImpactResource;

    /// <summary>Configure the beam and attach an impact marker when it loads.</summary>
    public override void Init()
    {
        MeshComponent beam;
        if (ImpactResource == null || !ObjectPrivate.TryGetFirstComponent(out beam) || !beam.IsScriptable)
        {
            Log.Write("StretchEndImpactExample needs a scriptable beam and an impact resource.");
            return;
        }
        beam.SetRenderStretchToHit(new RenderStretchToHitOptions {
            Axis = RenderStretchAxis.PositiveY, BaseLength = 1.0f, MaxLength = 50.0f,
            NoHit = RenderStretchNoHit.UseMaxLength
        }, configured => {
            if (!configured.Success) { Report(configured); return; }
            ScenePrivate.CreateCluster(ImpactResource, ObjectPrivate.Position, ObjectPrivate.Rotation, Vector.Zero, created => {
                if (!created.Success) { Report(created); return; }
                var marker = created.ClusterReference.GetObjectPrivate(0);
                marker.AttachTo(ObjectPrivate.ObjectId, Vector.Zero, Quaternion.Identity, new AttachOptions {
                    FollowParentStretchEnd = true,
                    OrientToHitNormal = true,
                    HideWhenNoHit = true,
                    ParentRemoved = AttachmentParentRemovedBehavior.DestroyChild
                }, Report);
            });
        });
    }

    private void Report(OperationCompleteEvent result)
    {
        if (!result.Success) Log.Write(result.Message);
    }
}
