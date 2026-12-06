using Meerkat.Abstractions;

namespace Meerkat.Plugins.MachineDemo;

/// <summary>
/// Shows what a plugin can add to the menu of a machine, one action for each thing an action can do:
/// run at once, sit on the card of a machine that does not answer, ask first, have something chosen,
/// and fail. None of them reaches the machine; they wait a moment and say what a real one would say.
/// The Server widget shows them without knowing this plugin.
/// </summary>
public sealed class MachineDemoPlugin : IMeerkatPlugin
{
    private static readonly string[] Services = ["nginx", "postgresql", "redis", "sshd", "cron", "docker", "node-exporter"];

    public void Load(IMeerkatApp app)
    {
        var actions = app.Machines.Actions;

        // Runs at once and says how it went.
        actions.Add(new MachineAction
        {
            Id = "hello",
            Label = "Say hello",
            SearchLabel = "Say hello to a server",
            Run = (machine, _, _) => Task.FromResult(WidgetActionResult.Success(
                $"Hello from {machine.Name}",
                machine.IsOnline ? "The machine answers." : "The machine does not answer at the moment.")),
        });

        // For a machine that does not answer: its card shows the action as a button of its own.
        actions.Add(new MachineAction
        {
            Id = "wake",
            Label = "Wake up",
            AppliesTo = machine => !machine.IsOnline,
            ShowOnOfflineCard = true,
            RunningText = (machine, _) => $"Waking {machine.Name} …",
            Run = async (machine, _, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                return WidgetActionResult.Success("Magic packet sent", "Demo: nothing was sent.");
            },
        });

        // Something is chosen first, and what was chosen is asked about before it runs.
        actions.Add(new MachineAction
        {
            Id = "restart-service",
            Label = "Restart service …",
            SearchLabel = "Restart a service on a server",
            Chooser = new MachineChooser
            {
                LoadingText = "Looking for services …",
                ChooseText = "Restart",
                Load = async (machine, cancellationToken) =>
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(800), cancellationToken);
                    return new WidgetMachineChoices(
                        $"{Services.Length} services on {machine.Name}",
                        [.. Services.Select(service => new WidgetMachineChoice(service, service, "active"))]);
                },
            },
            Confirm = (machine, service) => new WidgetActionConfirmation(
                $"Restart {service?.Title} on {machine.Name}?",
                "Whoever uses it is cut off for a moment.",
                "Restart"),
            RunningText = (_, service) => $"Restarting {service?.Title} …",
            Run = async (_, service, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken);
                return WidgetActionResult.Success($"{service?.Title} restarted", "Demo: nothing was restarted.");
            },
        });

        // An action that throws ends as a failure, which stays until it is closed and can be tried again.
        actions.Add(new MachineAction
        {
            Id = "fail",
            Label = "Fail on purpose",
            Run = async (machine, _, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                throw new InvalidOperationException($"ssh: connect to host {machine.Name} port 22: Connection refused");
            },
        });
    }
}
