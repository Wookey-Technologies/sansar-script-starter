using Sansar;
using Sansar.Script;
using Sansar.Simulation;

// Opt-in desktop held cursor ray example (#5859).
public class CommandHeldExample : SceneObjectScript
{
    public override void Init()
    {
        ScenePrivate.User.Subscribe(User.AddUser, OnAddUser);
    }

    private void OnAddUser(UserData data)
    {
        Client client = ScenePrivate.FindAgent(data.User).Client;
        client.SubscribeToCommand("Trigger", CommandAction.All | CommandAction.Held, OnTrigger, OnCancel);
    }

    private void OnTrigger(CommandData command)
    {
        if (command.Action == CommandAction.Held)
        {
            Vector aimDirection = (command.TargetingPosition - command.TargetingOrigin).Normalized();
            if (command.TargetingComponent != ComponentId.Invalid)
            {
                Log.Write(GetType().Name, $"Held hit {command.TargetingComponent} at {command.TargetingPosition} dir={aimDirection}");
            }
            else
            {
                Log.Write(GetType().Name, $"Held miss origin={command.TargetingOrigin} dir={aimDirection}");
            }
        }
    }

    private void OnCancel(CancelData data)
    {
        Log.Write(GetType().Name, "Subscription canceled: " + data.Message);
    }
}
