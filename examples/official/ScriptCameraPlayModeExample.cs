/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar.Script;
using Sansar.Simulation;

public class ScriptCameraPlayModeExample : SceneObjectScript
{
    public CameraComponent SceneCamera;

    private class PlayerView
    {
        public Client Client;
        public IEventSubscription Subscription;
        public bool PreferSceneView = true;
        public bool RequestedSceneView;
    }

    private readonly Dictionary<SessionId, PlayerView> players =
        new Dictionary<SessionId, PlayerView>();

    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, data => Watch(ScenePrivate.FindAgent(data.User)));
        ScenePrivate.User.Subscribe(User.RemoveUser, RemoveUser);
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) Watch(agent);
    }

    private void Watch(AgentPrivate agent)
    {
        if (agent == null || players.ContainsKey(agent.AgentInfo.SessionId)) return;
        var view = new PlayerView { Client = agent.Client };
        players.Add(agent.AgentInfo.SessionId, view);
        // Subscribe first, then read the property. Unknown is not Desktop.
        view.Subscription = view.Client.SubscribeToInputModeChanged(change => UpdateCamera(view));
        UpdateCamera(view);
    }

    // Connect this helper to your game's view menu. Keep one camera manager per
    // player. A VR transition preserves the preference but returns to player view.
    public void SetSceneViewPreference(SessionId session, bool enabled)
    {
        PlayerView view;
        if (!players.TryGetValue(session, out view)) return;
        view.PreferSceneView = enabled;
        UpdateCamera(view);
    }

    private void UpdateCamera(PlayerView view)
    {
        bool useScene = view.PreferSceneView && SceneCamera != null
            && view.Client.SupportsScriptCameraPlayMode
            && view.Client.InputMode == ClientInputMode.Desktop;
        if (useScene && !view.RequestedSceneView)
        {
            var options = new ScriptCameraOptions { FreeDesktopCursor = true, UseCameraFieldOfView = true };
            // Aim at the mouse while strafing. Older viewers keep their normal facing.
            if (view.Client.SupportsScriptCameraCursorAim)
            {
                options.AgentHeading = new ScriptCameraAgentHeadingSettings
                {
                    Mode = ScriptCameraAgentHeadingMode.FaceCursor
                };
            }
            view.Client.SetActiveCamera(SceneCamera, ScriptCameraControlMode.AgentControlOnly, options);
            view.RequestedSceneView = true;
        }
        else if (!useScene && view.RequestedSceneView)
        {
            view.Client.ResetCamera();
            view.RequestedSceneView = false;
        }
        // Re-entering Desktop applies this script's stored preference. The engine
        // itself does not restore a previous script camera or maintain a stack.
        // RequestedSceneView is our intent, not an acknowledgement of rendering.
    }

    private void RemoveUser(UserData data)
    {
        PlayerView view;
        if (!players.TryGetValue(data.User, out view)) return;
        view.Subscription.Unsubscribe();
        players.Remove(data.User);
    }
}
