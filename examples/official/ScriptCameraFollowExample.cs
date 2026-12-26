using System;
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
        public ScriptCameraOptions Options; // Last request, not an acknowledgement.
        public ulong Selection; // Changes if any script selects a camera or takes this one over.
        public IEventSubscription PendingRestore;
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
            CancelRestore(view);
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
            CancelRestore(view);
            view.Options = null; // The viewer leaves the follow camera by itself.
            return;
        }
        if (view.AwaitInitialDesktop)
        {
            view.AwaitInitialDesktop = false;
#if SCRIPT_CAMERA_TWO_AXIS
            Activate(view, ScriptCameraFollowAxes.Y | ScriptCameraFollowAxes.Z);
#else
            Activate(view, ScriptCameraFollowAxes.Y); // Keep height fixed during jumps.
#endif
        }
    }

    // Connect these to per-player game buttons or menu actions after VR or reset.
    public void UseForwardScroller(SessionId session) { Select(session, ScriptCameraFollowAxes.Y); }
    public void UseTwoAxisFollow(SessionId session) { Select(session, ScriptCameraFollowAxes.Y | ScriptCameraFollowAxes.Z); }

    private void Select(SessionId session, ScriptCameraFollowAxes axes)
    {
        View view;
        if (views.TryGetValue(session, out view)) Activate(view, axes);
    }

    private void Activate(View view, ScriptCameraFollowAxes axes)
    {
        if (SceneCamera == null || !view.Client.SupportsScriptCameraFollow ||
            view.Client.InputMode != ClientInputMode.Desktop) return;
        SetFollow(view, axes, null, .10f, false);
    }

    // Call at wave entry. A late cap holds the eye even if it has passed the estimate.
    public void Freeze(SessionId session, float estimatedCameraY)
    {
        var view = ActiveView(session);
        if (view != null)
            SetFollow(view, view.Options.Follow.Axes, estimatedCameraY + .5f, .10f, true);
    }

    // Call at wave end. Catch up gently, then restore normal damping.
    public void Release(SessionId session)
    {
        var view = ActiveView(session);
        if (view == null) return;
        SetFollow(view, view.Options.Follow.Axes, null, .45f, true);
        var released = view.Options;
        // SetFollow, VR entry and leaving the scene cancel this. Scripts can't see every
        // exit, such as the teleport tool, but the viewer ignores ContinueFromActive then.
        view.PendingRestore = Timer.Create(TimeSpan.FromSeconds(1.5), () =>
        {
            view.PendingRestore = null;
            if (ActiveView(session) == view && view.Options == released)
                SetFollow(view, released.Follow.Axes, null, .10f, true);
        });
    }

    // Also call this from the game's own exits, such as a seat's SitObject event.
    private static void CancelRestore(View view)
    {
        if (view.PendingRestore != null) view.PendingRestore.Unsubscribe();
        view.PendingRestore = null;
    }

    // Null once any other script has selected, continued or reset the camera, even if it
    // chose SceneCamera. The player may have left the camera without scripts knowing.
    private View ActiveView(SessionId session)
    {
        View view;
        if (!views.TryGetValue(session, out view) || view.Options == null ||
            !view.Client.SupportsScriptCameraFollowContinue ||
            view.Client.InputMode != ClientInputMode.Desktop) return null;
        return view.Client.ActiveCameraSelectionId == view.Selection ? view : null;
    }

    private void SetFollow(View view, ScriptCameraFollowAxes axes, float? capY, float halfLifeY, bool continueFromActive)
    {
        CancelRestore(view);
        // Use a fresh snapshot so continuation applies only to this request.
        var options = new ScriptCameraOptions
        {
            FreeDesktopCursor = true,
            UseCameraFieldOfView = true,
            Follow = new ScriptCameraFollowSettings
            {
                Axes = axes,
                ContinueFromActive = continueFromActive,
                UseActivationOffset = true,
                HalfLife = new Sansar.Vector(0, halfLifeY, 0),
                WorldBounds = capY.HasValue ? new ScriptCameraWorldBounds
                {
                    Axes = ScriptCameraFollowAxes.Y,
                    Min = new Sansar.Vector(0, -100000f, 0),
                    Max = new Sansar.Vector(0, capY.Value, 0)
                } : null
            }
        };
        view.Client.SetActiveCamera(SceneCamera, ScriptCameraControlMode.AgentControlOnly, options);
        view.Options = options;
        // Save this after continuing too. If another script calls Freeze or Release, that
        // script becomes the camera's owner and the ID changes.
        view.Selection = view.Client.ActiveCameraSelectionId;
    }
}
