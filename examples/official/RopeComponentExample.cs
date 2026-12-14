/* This content is licensed under the terms of the Creative Commons Attribution 4.0 International License.
 * When using this content, you must:
 * •    Acknowledge that the content is from the Sansar Knowledge Base.
 * •    Include our copyright notice: "© 2017 Linden Research, Inc."
 * •    Indicate that the content is licensed under the Creative Commons Attribution-Share Alike 4.0 International License.
 * •    Include the URL for, or link to, the license summary at https://creativecommons.org/licenses/by-sa/4.0/deed.hi (and, if possible, to the complete license terms at https://creativecommons.org/licenses/by-sa/4.0/legalcode.en).
 * For example:
 * "This work uses content from the Sansar Knowledge Base. © 2017 Linden Research, Inc. Licensed under the Creative Commons Attribution 4.0 International License (license summary available at https://creativecommons.org/licenses/by-sa/4.0/ and complete license terms available at https://creativecommons.org/licenses/by-sa/4.0/legalcode.en)."
 */
using Sansar;
using Sansar.Script;
using Sansar.Simulation;
using System;

/// <summary>Example script demonstrating <see cref="RopeComponent"/> reeling, retargeting, events, and runtime rope creation.</summary>
public class RopeComponentExample : SceneObjectScript
{
    private RopeComponent _rope;

    /// <summary>Subscribes to rope events, reels the rope in, and creates an invisible tether.</summary>
    public override void Init()
    {
        if (!ObjectPrivate.TryGetFirstComponent<RopeComponent>(out _rope))
        {
            _rope = ScenePrivate.FindRope("WinchRope");
        }

        if (_rope == null || !_rope.IsValid)
        {
            Log.Write("No RopeComponent found.");
            return;
        }

        RopeComponent[] allRopes = ObjectPrivate.GetComponents<RopeComponent>();
        RopeEndInfo endInfo = _rope.GetEnd(RopeEnd.End);
        Log.Write($"Found {allRopes.Length} rope(s); name={_rope.Name}, len={_rope.Length:F2}m, span={_rope.GetSpan():F2}m, tension={_rope.GetTension():F1}N, endKind={endInfo.Kind}");

        _rope.Subscribe(RopeEventType.Attached | RopeEventType.Detached | RopeEventType.Broken | RopeEventType.Destroyed, (RopeData data) =>
        {
            Log.Write($"Rope event {data.EventType} on {data.End} (reason={data.Reason}, old={data.OldTarget.Kind}, new={data.NewTarget.Kind})");
        });

        _rope.SetLength(1.25f, 0.5f, (OperationCompleteEvent op) =>
        {
            Log.Write($"SetLength completed: success={op.Success}");
        });

        RigidBodyComponent body;
        if (ObjectPrivate.TryGetFirstComponent<RigidBodyComponent>(out body))
        {
            var settings = new RopeSettings
            {
                Name = "RuntimeTether",
                Look = RopeLook.None,
                Length = 2.0f,
                Holds = true
            };
            ScenePrivate.CreateRope(
                settings,
                RopeAttachment.Body(body, Vector.Zero),
                RopeAttachment.World(ObjectPrivate.Position + new Vector(0, 0, 2.0f)),
                (CreateRopeData created) =>
                {
                    if (created.Success && created.Rope != null)
                    {
                        Log.Write($"Created runtime tether {created.Rope.Name} (valid={created.Rope.IsValid})");
                    }
                });
        }
    }
}
