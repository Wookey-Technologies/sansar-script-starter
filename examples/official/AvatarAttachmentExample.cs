using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using System;
using System.Collections.Generic;

// Put on a clickable object, optionally with a trigger/collider. Use single-object
// resources with a movable body or Movable From Script enabled. Tune offsets for
// your content: metres at avatar scale 1, multiplied by the wearer's avatar scale.
/// <summary>Click to equip/unequip; collision or trigger entry equips the visitor.</summary>
public class AvatarAttachmentExample : SceneObjectScript
{
    /// <summary>A hat resource for Head.</summary>
    public ClusterResource Hat;
    /// <summary>A chest resource for ChestAttachment.</summary>
    public ClusterResource ChestPiece;
    /// <summary>A face resource for NoseBridge.</summary>
    public ClusterResource FacePiece;
    /// <summary>Hat offset in bone-local metres at avatar scale 1.</summary>
    public Vector HatOffset;
    /// <summary>Chest offset in bone-local metres at avatar scale 1.</summary>
    public Vector ChestOffset;
    /// <summary>Face offset in bone-local metres at avatar scale 1.</summary>
    public Vector FaceOffset;

    private class PendingPiece
    {
        public Cluster Cluster;
        public ObjectId Id;
    }
    private class Equipment
    {
        public bool Active = true;
        public readonly Dictionary<ObjectId, Cluster> Pieces = new Dictionary<ObjectId, Cluster>();
        public readonly List<PendingPiece> Pending = new List<PendingPiece>();
    }
    private readonly Dictionary<SessionId, Equipment> equipment = new Dictionary<SessionId, Equipment>();

    /// <summary>Listen for clicks, collisions and departure.</summary>
    public override void Init()
    {
        ObjectPrivate.AddInteraction("Equip / unequip", true, added => {
            if (added.Success) added.Interaction.Subscribe(click => {
                var agent = ScenePrivate.FindAgent(click.AgentId);
                if (agent == null) return;
                if (equipment.ContainsKey(click.AgentId)) Unequip(agent);
                else Equip(agent);
            });
            else Report(added);
        });
        RigidBodyComponent body;
        if (ObjectPrivate.TryGetFirstComponent(out body))
            body.Subscribe(CollisionEventType.AllCollisions, hit => {
                if (hit.Phase == CollisionEventPhase.TriggerExit) return;
                var agent = ScenePrivate.FindAgent(hit.HitComponentId.ObjectId);
                if (agent != null) Equip(agent);
            });
        ScenePrivate.User.Subscribe(User.RemoveUser, left => {
            Equipment saved;
            if (equipment.TryGetValue(left.User, out saved))
            {
                saved.Active = false;
                saved.Pieces.Clear();
            }
            // Native cleanup destroys rezzed pieces and resets scene-native pieces.
            // Forget committed handles; pending callbacks must dispose their own creations.
            equipment.Remove(left.User);
        });
    }

    private void Equip(AgentPrivate agent)
    {
        var session = agent.AgentInfo.SessionId;
        if (equipment.ContainsKey(session)) return;
        var saved = new Equipment();
        equipment.Add(session, saved);
        CreatePiece(agent, session, saved, Hat, AvatarBone.Head, HatOffset);
        CreatePiece(agent, session, saved, ChestPiece, AvatarBone.ChestAttachment, ChestOffset);
        CreatePiece(agent, session, saved, FacePiece, AvatarBone.NoseBridge, FaceOffset);
    }

    private void CreatePiece(AgentPrivate agent, SessionId session, Equipment saved,
        ClusterResource resource, AvatarBone bone, Vector offset)
    {
        if (resource == null || !agent.HasBone(bone)) return;
        var pending = new PendingPiece();
        saved.Pending.Add(pending);
        ScenePrivate.CreateCluster(resource, ObjectPrivate.Position, Quaternion.Identity, Vector.Zero, created => {
            if (!created.Success) { saved.Pending.Remove(pending); Report(created); return; }
            pending.Cluster = created.ClusterReference;
            if (!saved.Active || created.ClusterReference.ObjectPrivateCount != 1)
            {
                saved.Pending.Remove(pending);
                created.ClusterReference.Destroy();
                return;
            }
            var child = created.ClusterReference.GetObjectPrivate(0);
            pending.Id = child.ObjectId;
            // New pieces are not held. Release a held object before attaching it.
            child.AttachTo(session, bone, offset, Quaternion.Identity, result => {
                saved.Pending.Remove(pending);
                if (result.Success) saved.Pieces.Add(pending.Id, pending.Cluster);
                if (!result.Success || !saved.Active)
                {
                    // Failed admission never entered native avatar cleanup. Also
                    // dispose a piece whose equip was cancelled while it loaded.
                    saved.Pieces.Remove(pending.Id);
                    DestroyPiece(pending.Id, pending.Cluster);
                    Report(result);
                }
            });
        });
    }

    private void Unequip(AgentPrivate agent)
    {
        var session = agent.AgentInfo.SessionId;
        Equipment saved;
        if (!equipment.TryGetValue(session, out saved)) return;
        saved.Active = false;
        equipment.Remove(session);
        var pieces = new Dictionary<ObjectId, Cluster>(saved.Pieces);
        saved.Pieces.Clear();
        var attached = new HashSet<ObjectId>(agent.GetAttachedObjects());
        // Only unequip this instance's recorded pieces that still belong to this avatar.
        foreach (var piece in pieces)
        {
            if (!attached.Contains(piece.Key)) continue;
            var child = ScenePrivate.FindObject(piece.Key);
            if (child == null) continue;
            child.Detach(false, result => { Report(result); DestroyPiece(piece.Key, piece.Value); });
        }
        // Attachments outlive script stop. This example owns cosmetic identity only;
        // combat still targets armor, so games must track armor-to-wearer identity.
    }

    private void DestroyPiece(ObjectId id, Cluster cluster)
    {
        // Departure can remove the piece before an asynchronous detach callback.
        // A piece already detached survives departure and still needs disposal.
        if (ScenePrivate.FindObject(id) == null) return;
        try { cluster.Destroy(); } catch (NullReferenceException) { }
    }

    private void Report(OperationCompleteEvent result)
    {
        if (!result.Success) Log.Write(result.Message);
    }
}
