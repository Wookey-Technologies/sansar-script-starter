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

/// <summary>Example script demonstrating runtime <see cref="JointComponent"/> creation, retargeting, settings updates, and destruction.</summary>
public class JointRuntimeExample : SceneObjectScript
{
    /// <summary>Optional secondary object whose rigid body the tether will be retargeted to.</summary>
    public ObjectId AnchorObject = ObjectId.Invalid;

    private RigidBodyComponent _body;

    /// <summary>Starts the runtime joint demonstration coroutine on a free dynamic box.</summary>
    public override void Init()
    {
        if (!ObjectPrivate.TryGetFirstComponent<RigidBodyComponent>(out _body))
        {
            Log.Write("No RigidBodyComponent on this object.");
            return;
        }

        StartCoroutine(RunDemo);
    }

    private void RunDemo()
    {
        // 1. Create a Tether to World above this free box.
        JointFrame childAnchor = JointFrame.Identity;
        JointFrame worldAnchor = new JointFrame(ObjectPrivate.Position + new Vector(0.0f, 0.0f, 2.0f));
        JointSettings tetherSettings = new JointSettings
        {
            TetherLength = 2.0f,
            Stretch = 10.0f
        };

        RigidBodyComponent.CreateJointData created = null;
        bool done = false;
        _body.CreateJoint(JointType.Tether, ComponentId.Invalid, childAnchor, worldAnchor, tetherSettings,
            (RigidBodyComponent.CreateJointData data) =>
            {
                created = data;
                done = true;
            });
        while (!done)
        {
            Wait(TimeSpan.FromMilliseconds(50));
        }

        if (created == null || !created.Success || created.Joint == null)
        {
            Log.Write($"CreateJoint failed: {created?.Message}");
            return;
        }

        JointComponent joint = created.Joint;
        joint.Subscribe(JointEventType.Retargeted | JointEventType.Destroyed, (JointData ev) =>
        {
            Log.Write($"Joint event={ev.EventType} reason={ev.Reason} oldBody={ev.OldTargetBody} newBody={ev.NewTargetBody} newAgent={ev.NewTargetAgent}");
        });

        Wait(TimeSpan.FromSeconds(1.0));

        // 2. Retarget the tether to another rigid body if configured.
        if (AnchorObject != ObjectId.Invalid)
        {
            ObjectPrivate otherObj = ScenePrivate.FindObject(AnchorObject);
            RigidBodyComponent otherBody;
            if (otherObj != null && otherObj.TryGetFirstComponent<RigidBodyComponent>(out otherBody))
            {
                WaitFor(joint.Retarget, otherBody.ComponentId, JointFrame.Identity);
                Wait(TimeSpan.FromSeconds(1.0));
            }
        }

        // 3. Retarget the tether to a present avatar's right hand if anyone is in the scene.
        foreach (AgentPrivate agent in ScenePrivate.GetAgents())
        {
            if (agent != null)
            {
                WaitFor(joint.Retarget, agent.AgentInfo.SessionId, AvatarBone.RightHand, JointFrame.Identity);
                Wait(TimeSpan.FromSeconds(1.0));
                break;
            }
        }

        // 4. Adjust tether length / stretch settings and destroy the tether.
        JointSettings updatedTether = joint.GetSettings();
        updatedTether.TetherLength = 1.25f;
        updatedTether.Stretch = 25.0f;
        WaitFor(joint.SetSettings, updatedTether);
        Wait(TimeSpan.FromSeconds(1.0));

        WaitFor(joint.Destroy);

        // 5. Create a Hinge to World, change its angular limits, then destroy it.
        JointSettings hingeSettings = JointSettings.Default;
        hingeSettings.LimitEnabled = true;
        hingeSettings.LimitMin = -45.0f;
        hingeSettings.LimitMax = 45.0f;

        RigidBodyComponent.CreateJointData hingeCreated = null;
        done = false;
        _body.CreateJoint(JointType.Hinge, ComponentId.Invalid, JointFrame.Identity, new JointFrame(ObjectPrivate.Position), hingeSettings,
            (RigidBodyComponent.CreateJointData data) =>
            {
                hingeCreated = data;
                done = true;
            });
        while (!done)
        {
            Wait(TimeSpan.FromMilliseconds(50));
        }

        if (hingeCreated != null && hingeCreated.Success && hingeCreated.Joint != null)
        {
            JointComponent hinge = hingeCreated.Joint;
            JointSettings widerLimits = hinge.GetSettings();
            widerLimits.LimitEnabled = true;
            widerLimits.LimitMin = -90.0f;
            widerLimits.LimitMax = 90.0f;
            WaitFor(hinge.SetSettings, widerLimits);
            Wait(TimeSpan.FromSeconds(1.0));
            WaitFor(hinge.Destroy);
        }
    }
}
