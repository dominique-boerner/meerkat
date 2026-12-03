using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;

namespace Meerkat.Widgets.Server.ViewModels;

/// <summary>What other widgets offer for a machine: in its menu, on its card and in the action search.</summary>
public sealed partial class ServerWidgetViewModel
{
    private const string MachineActionPrefix = "machine:";

    /// <summary>The id under which the action search offers a machine action of another widget.</summary>
    public static string MachineActionId(string widgetId, string actionId) => $"{MachineActionPrefix}{widgetId}:{actionId}";

    private static (string WidgetId, string ActionId, string Title, bool OnOfflineCard) MenuKey(WidgetMachineActionOffer offer) =>
        (offer.WidgetId, offer.Action.Id, offer.Action.Title, offer.Action.ShowOnOfflineCard);

    private static bool Is(WidgetMachineActionOffer offer, string widgetId, string actionId) =>
        offer.WidgetId == widgetId && offer.Action.Id == actionId;

    private static WidgetMachineActionOffer? FindOffer(HostViewModel host, string widgetId, string actionId) =>
        host.Offers.FirstOrDefault(offer => Is(offer, widgetId, actionId));

    // The title of the menu without what announces a question, for texts about the action.
    private static string NameOf(WidgetMachineActionOffer offer) => offer.Action.Title.TrimEnd(' ', '…', '.');

    private void OnMachineActionsChanged(object? sender, EventArgs e) => ShowMachineActions();

    /// <summary>Asks what is offered for each machine now and brings menus and cards up to date.</summary>
    private void ShowMachineActions()
    {
        if (machineActions is null)
        {
            return;
        }

        foreach (var host in Hosts)
        {
            // What a machine that is off needs comes first; the rest keeps the order of the widgets.
            IReadOnlyList<WidgetMachineActionOffer> offers =
            [
                .. machineActions.For(new WidgetMachine(host.Host.Id, host.Name, host.IsOnline))
                    .OrderByDescending(offer => offer.Action.ShowOnOfflineCard),
            ];
            var isNewMenu = !offers.Select(MenuKey).SequenceEqual(host.Offers.Select(MenuKey));

            // Kept even if the menu stays: what an action does may have changed with the state of the machine.
            host.Offers = offers;
            if (isNewMenu)
            {
                host.Menu = BuildMenu(host);
                host.OfflineActions = [.. offers.Where(offer => offer.Action.ShowOnOfflineCard).Select(offer => MachineMenuEntry(host, offer))];
            }

            if (host.Prompt is { Offer: var prompted } && FindOffer(host, prompted.WidgetId, prompted.Action.Id) is null)
            {
                host.Prompt = null;
            }
        }
    }

    private IEnumerable<HostMenuEntry> MachineMenuEntries(HostViewModel host) => host.Offers.Select(offer => MachineMenuEntry(host, offer));

    private HostMenuEntry MachineMenuEntry(HostViewModel host, WidgetMachineActionOffer offer) => new(
        offer.Action.Title,
        new AsyncRelayCommand(() => ChooseMachineActionAsync(host, offer.WidgetId, offer.Action.Id)));

    private async Task ChooseMachineActionAsync(HostViewModel host, string widgetId, string actionId)
    {
        if (FindOffer(host, widgetId, actionId) is not { } offer)
        {
            return;
        }

        if (offer.Action.Chooser is { } chooser)
        {
            await OpenChooserAsync(host, offer, chooser);
        }
        else
        {
            await AskOrRunAsync(host, offer, new MachineActionPrompt(host, offer), choice: null);
        }
    }

    private async Task OpenChooserAsync(HostViewModel host, WidgetMachineActionOffer offer, WidgetMachineChooser chooser)
    {
        var prompt = new MachineActionPrompt(host, offer);
        host.Prompt = prompt;
        var cancellationToken = _cancellation?.Token ?? CancellationToken.None;
        WidgetMachineChoices choices;
        try
        {
            choices = await chooser.Load(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            choices = new WidgetMachineChoices($"{NameOf(offer)}: the choices could not be loaded.", []) { Details = exception.Message };
        }

        // Closed in the meantime, the prompt is simply no longer shown.
        prompt.Apply(choices);
    }

    /// <summary>Shows the question of the action on the card, or runs it if it has none.</summary>
    private async Task AskOrRunAsync(HostViewModel host, WidgetMachineActionOffer offer, MachineActionPrompt prompt, WidgetMachineChoice? choice)
    {
        WidgetActionConfirmation? confirmation;
        try
        {
            confirmation = offer.Action.Confirm?.Invoke(choice);
        }
        catch (Exception exception)
        {
            // Not knowing whether to ask means not running it.
            host.Prompt = null;
            ShowNotice(new HostNotice(host.Host.Id, MachineActionId(offer.WidgetId, offer.Action.Id), $"{NameOf(offer)} failed.", timeProvider.GetLocalNow())
            {
                IsFailure = true,
                Details = exception.Message,
            });
            return;
        }

        if (confirmation is null)
        {
            host.Prompt = null;
            await RunMachineActionAsync(host, offer, choice);
            return;
        }

        prompt.Ask(choice, confirmation);
        host.Prompt = prompt;
    }

    /// <summary>Runs an action and says with the machine how that goes.</summary>
    private async Task<WidgetActionResult> RunMachineActionAsync(HostViewModel host, WidgetMachineActionOffer offer, WidgetMachineChoice? choice)
    {
        var key = MachineActionId(offer.WidgetId, offer.Action.Id);
        var running = new HostNotice(host.Host.Id, key, $"{NameOf(offer)} …", timeProvider.GetLocalNow()) { IsRunning = true };
        WidgetActionResult result;
        try
        {
            running = running with { Text = offer.Action.RunningText?.Invoke(choice) ?? running.Text };
            ShowNotice(running);

            // Not to be cancelled: once it is on its way, how it ended is worth knowing.
            result = await offer.Action.Run(choice, CancellationToken.None);
        }
        catch (Exception exception)
        {
            result = WidgetActionResult.Failure($"{NameOf(offer)} failed.", exception.Message);
        }

        _notices.Remove(running);

        // The machine may have been taken off the widget in the meantime.
        if (result.Message is { } message && Hosts.Any(candidate => candidate.Host.Id == running.HostId))
        {
            ShowNotice(running with
            {
                Text = message,
                At = timeProvider.GetLocalNow(),
                IsRunning = false,
                IsFailure = !result.Succeeded,
                Details = result.Detail,
            });
        }
        else
        {
            ShowNotices();
        }

        return result;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ChooseMachineChoiceAsync(MachineChoiceViewModel choice)
    {
        var prompt = choice.Prompt;
        if (prompt.Host.Prompt == prompt)
        {
            await AskOrRunAsync(prompt.Host, prompt.Offer, prompt, choice.Choice);
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ConfirmMachineActionAsync(HostViewModel host)
    {
        if (host.Prompt is { IsAsking: true } prompt)
        {
            host.Prompt = null;
            await RunMachineActionAsync(host, prompt.Offer, prompt.Chosen);
        }
    }

    [RelayCommand]
    private void CloseMachineAction(HostViewModel host) => host.Prompt = null;

    /// <summary>One action of the search for each kind of machine action, with the machines that offer it as targets.</summary>
    private IEnumerable<WidgetAction> MachineSearchActions() => Hosts
        .SelectMany(host => host.Offers)
        .Where(offer => offer.Action.SearchTitle is not null)
        .GroupBy(offer => (offer.WidgetId, ActionId: offer.Action.Id))
        .OrderByDescending(group => group.First().Action.ShowOnOfflineCard)
        .Select(group => MachineSearchAction(group.Key.WidgetId, group.Key.ActionId, group.First().Action.SearchTitle!));

    // For what is meant for machines that are off, whether a machine is one of them says more than its address.
    private static string TargetHint(HostViewModel host, WidgetMachineActionOffer offer) =>
        host.IsOff ? "off" : host.IsOnline && offer.Action.ShowOnOfflineCard ? "online" : host.Address;

    private WidgetAction MachineSearchAction(string widgetId, string actionId, string title) => new()
    {
        Id = MachineActionId(widgetId, actionId),
        Title = title,
        TargetPrompt = "Choose a server …",
        Targets = () =>
        [
            new WidgetActionTargetGroup("Servers",
            [
                .. Hosts.Where(host => FindOffer(host, widgetId, actionId) is not null).Select(host => new WidgetActionTarget(
                    host.Host.Id,
                    host.Name,
                    TargetHint(host, FindOffer(host, widgetId, actionId)!),
                    host.IsOnline ? WidgetSeverity.Ok : host.IsIdle ? null : WidgetSeverity.Error)),
            ]),
        ],

        // With a choice to make first, the question is asked on the card, after it.
        Confirm = target => Hosts.FirstOrDefault(host => host.Host.Id == target?.Id) is { } host
            && FindOffer(host, widgetId, actionId) is { Action: { Chooser: null } action }
                ? action.Confirm?.Invoke(null)
                : null,
        Run = async (target, cancellationToken) =>
        {
            if (Hosts.FirstOrDefault(host => host.Host.Id == target?.Id) is not { } host || FindOffer(host, widgetId, actionId) is not { } offer)
            {
                return WidgetActionResult.Failure($"{target?.Title ?? "The server"} does not offer this right now");
            }

            if (offer.Action.Chooser is not { } chooser)
            {
                return await RunMachineActionAsync(host, offer, choice: null);
            }

            overlayCommands.ShowWidget(ServerWidget.WidgetId);
            _ = OpenChooserAsync(host, offer, chooser);
            return WidgetActionResult.Done;
        },
    };
}
