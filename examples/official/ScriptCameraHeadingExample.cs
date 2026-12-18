/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using Sansar;
using Sansar.Script;
using Sansar.Simulation;

public class ScriptCameraHeadingExample : SceneObjectScript
{
    public CameraComponent StationCamera;

    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, data => ApplyHeadingLock(ScenePrivate.FindAgent(data.User)));
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) ApplyHeadingLock(agent);
    }

    private void ApplyHeadingLock(AgentPrivate agent)
    {
        if (agent == null || StationCamera == null || !agent.Client.SupportsScriptCameraHeading) return;

#if SCRIPT_CAMERA_FIXED_HEADING
        // Lock avatar heading to a fixed world-space forward (+X for a side-scroller).
        var heading = new ScriptCameraAgentHeadingSettings
        {
            Mode = ScriptCameraAgentHeadingMode.Fixed,
            Forward = new Vector(1, 0, 0)
        };
#else
        // Keep the avatar upright and facing the script camera's horizontal forward;
        // back walks backwards and left/right strafe without turning.
        var heading = new ScriptCameraAgentHeadingSettings
        {
            Mode = ScriptCameraAgentHeadingMode.FaceCamera
        };
#endif
        agent.Client.SetActiveCamera(StationCamera, ScriptCameraControlMode.AgentControlOnly,
            new ScriptCameraOptions
            {
                AgentHeading = heading
            });
    }
}
