/* This content is licensed under the terms of the Creative Commons Attribution 4.0 International License.
 * When using this content, you must:
 * •    Acknowledge that the content is from the Sansar Knowledge Base.
 * •    Include our copyright notice: "© 2017 Linden Research, Inc."
 * •    Indicate that the content is licensed under the Creative Commons Attribution-Share Alike 4.0 International License.
 * •    Include the URL for, or link to, the license summary at https://creativecommons.org/licenses/by-sa/4.0/deed.hi (and, if possible, to the complete license terms at https://creativecommons.org/licenses/by-sa/4.0/legalcode.en).
 * For example:
 * "This work uses content from the Sansar Knowledge Base. © 2017 Linden Research, Inc. Licensed under the Creative Commons Attribution 4.0 International License (license summary available at https://creativecommons.org/licenses/by-sa/4.0/ and complete license terms available at https://creativecommons.org/licenses/by-sa/4.0/legalcode.en)."
 */
using Sansar.Script;
using Sansar.Simulation;
using System;

/// <summary>Example script demonstrating <see cref="JointComponent"/> motor control and break events.</summary>
public class JointComponentExample : SceneObjectScript
{
    private JointComponent _joint;

    /// <summary>Initializes the joint component subscription and drives a Hinge motor to 90 degrees.</summary>
    public override void Init()
    {
        if (!ObjectPrivate.TryGetFirstComponent<JointComponent>(out _joint))
        {
            Log.Write("No JointComponent on this object.");
            return;
        }

        Log.Write($"Joint type={_joint.Type}, enabled={_joint.IsEnabled}, broken={_joint.IsBroken}");

        _joint.Subscribe(JointEventType.Broken, (JointData data) =>
        {
            Log.Write($"Joint broke on object {data.ObjectId}!");
        });

        if (_joint.Type == JointType.Hinge)
        {
            _joint.SetMotorTarget(90.0f);
            Log.Write($"Current hinge angle: {_joint.GetPosition():F1} deg");
        }
    }
}
