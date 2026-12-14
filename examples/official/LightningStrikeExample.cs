using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Lightning rod: pressing 1 strikes this object. A Strike's Position is its ground contact, so every viewer sees
// the same bolt hit the object's origin; move the object to aim it. Start is absolute server-clock seconds: the
// command's SimulationFrame gives the clock (90 frames per second), and the bolt is scheduled half a second ahead.
public class LightningStrikeExample : SceneObjectScript
{
    private const double FrameSeconds = 1.0 / 90.0;
    private ulong nextId = 0;

    public override void Init()
    {
        // Enable explicit strikes without automatic ones (Amount 0 stops the weather's own strikes).
        ScenePrivate.SetLightning(new LightningProperties {
            Fields = LightningFields.Enabled | LightningFields.StrikeEnabled | LightningFields.Amount,
            Enabled = true, StrikeEnabled = true, Amount = 0.0f
        }, 0.0f, InterpolationMode.Step);
        ScenePrivate.User.Subscribe(User.AddUser, (UserData data) => Listen(ScenePrivate.FindAgent(data.User)));
        foreach (AgentPrivate agent in ScenePrivate.GetAgents()) Listen(agent);
    }

    private void Listen(AgentPrivate agent)
    {
        if (agent != null) agent.Client.SubscribeToCommand("Action1", CommandAction.Pressed, Strike, null);
    }

    private void Strike(CommandData data)
    {
        ++nextId;
        ScenePrivate.AddLightningEvents(new[] { new LightningEvent {
            EventId = nextId,
            Type = LightningEventType.Strike,
            Start = data.SimulationFrame * FrameSeconds + 0.5,
            Position = ObjectPrivate.Position, // the bolt ends exactly here
            Direction = new Vector(0, 0, -1),  // unused by strikes, but must be nonzero
            Intensity = 1.0f,
            Seed = (uint)nextId                // the bolt's shape; the ground contact does not depend on it
        } }, complete => {
            if (!complete.Success) Log.Write("Strike failed: " + complete.Message);
        });
    }
}
