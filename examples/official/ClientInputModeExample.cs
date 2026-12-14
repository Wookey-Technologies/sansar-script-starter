/* This example is licensed under the Creative Commons Attribution 4.0 International License.
 * Copyright 2026 Sansar, Inc. https://creativecommons.org/licenses/by/4.0/
 */
using System.Collections.Generic;
using Sansar.Script;
using Sansar.Simulation;

// Observe actual presentation state rather than animation/hand activity.
// Supporting viewers report SupportsScriptCameraPlayMode=true; scripts must
// still check the capability for older viewers before requesting play mode.
public class ClientInputModeExample : SceneObjectScript
{
    private readonly Dictionary<SessionId, IEventSubscription> subscriptions =
        new Dictionary<SessionId, IEventSubscription>();

    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, AddUser);
        ScenePrivate.User.Subscribe(User.RemoveUser, RemoveUser);
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) Watch(agent);
    }

    private void AddUser(UserData data) { Watch(ScenePrivate.FindAgent(data.User)); }

    private void Watch(AgentPrivate agent)
    {
        if (agent == null || subscriptions.ContainsKey(agent.AgentInfo.SessionId)) return;
        Client client = agent.Client;
        // Subscribe first, then read. Unknown means keep the ordinary player view.
        subscriptions.Add(agent.AgentInfo.SessionId, client.SubscribeToInputModeChanged(data =>
        {
            Log.Write($"{data.SessionId}: {data.PreviousMode} -> {data.InputMode}; property={client.InputMode}");
        }));
        Log.Write($"{agent.AgentInfo.SessionId}: mode={client.InputMode}; camera play mode={client.SupportsScriptCameraPlayMode}");
    }

    private void RemoveUser(UserData data)
    {
        IEventSubscription subscription;
        if (!subscriptions.TryGetValue(data.User, out subscription)) return;
        subscription.Unsubscribe();
        subscriptions.Remove(data.User);
    }
}
