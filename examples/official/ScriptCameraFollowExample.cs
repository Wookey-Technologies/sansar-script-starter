using System.Collections.Generic;
using Sansar.Script;
using Sansar.Simulation;

public class LocalPlayerCameraFollow : SceneObjectScript
{
    public CameraComponent SceneCamera;

    private class View
    {
        public Client Client;
        public IEventSubscription ModeSubscription;
        public bool AwaitInitialDesktop = true;
        public bool Requested; // intent only; not an acknowledgement
    }

    private readonly Dictionary<SessionId, View> views =
        new Dictionary<SessionId, View>();

    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser,
            data => Watch(ScenePrivate.FindAgent(data.User)));
        ScenePrivate.User.Subscribe(User.RemoveUser, data =>
        {
            View view;
            if (!views.TryGetValue(data.User, out view)) return;
            view.ModeSubscription.Unsubscribe();
            views.Remove(data.User);
        });
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) Watch(agent);
    }

    private void Watch(AgentPrivate agent)
    {
        if (agent == null || views.ContainsKey(agent.AgentInfo.SessionId)) return;
        var view = new View { Client = agent.Client };
        views.Add(agent.AgentInfo.SessionId, view);
        view.ModeSubscription = view.Client.SubscribeToInputModeChanged(
            change => ModeChanged(view)); // subscribe before reading InputMode
        ModeChanged(view);
    }

    private void ModeChanged(View view)
    {
        if (view.Client.InputMode == ClientInputMode.Unknown) return;
        if (view.Client.InputMode == ClientInputMode.VR)
        {
            view.AwaitInitialDesktop = false;
            if (view.Requested) view.Client.ResetCamera();
            view.Requested = false;
            return;
        }
        if (view.AwaitInitialDesktop)
        {
            view.AwaitInitialDesktop = false;
#if SCRIPT_CAMERA_TWO_AXIS
            Activate(view, true); // two-axis example: horizontal and jump height
#else
            Activate(view, false); // side-scroller example: horizontal only
#endif
        }
        // After VR/teleport/sit, a game button can call UseSideScroller or
        // UseTwoAxisFollow explicitly. No per-frame reactivation/poll loop.
    }

    // Connect these to per-session game buttons/menu actions.
    public void UseSideScroller(SessionId session) { Select(session, false); }
    public void UseTwoAxisFollow(SessionId session) { Select(session, true); }

    private void Select(SessionId session, bool followJumpHeight)
    {
        View view;
        if (views.TryGetValue(session, out view)) Activate(view, followJumpHeight);
    }

    private void Activate(View view, bool followJumpHeight)
    {
        if (SceneCamera == null || !view.Client.SupportsScriptCameraFollow ||
            view.Client.InputMode != ClientInputMode.Desktop) return;

        var follow = new ScriptCameraFollowSettings
        {
            // X: horizontal follow, no vertical bob when the avatar jumps.
            // X|Z: follow horizontal AND jump height; world Y stays fixed.
            Axes = followJumpHeight
                ? ScriptCameraFollowAxes.X | ScriptCameraFollowAxes.Z
                : ScriptCameraFollowAxes.X,
            UseActivationOffset = true,
            DeadZone = new Sansar.Vector(0, 0, 0),
            HalfLife = new Sansar.Vector(0, 0, 0),
            WorldBounds = new ScriptCameraWorldBounds
            {
                Axes = ScriptCameraFollowAxes.X,
                Min = new Sansar.Vector(-10, 0, 0),
                Max = new Sansar.Vector(30, 0, 0)
            }
        };
        view.Client.SetActiveCamera(SceneCamera,
            ScriptCameraControlMode.AgentControlOnly,
            new ScriptCameraOptions
            {
                FreeDesktopCursor = true,
                UseCameraFieldOfView = true,
                Follow = follow
            });
        view.Requested = true;
    }
}
