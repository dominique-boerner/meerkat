using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Server.Monitoring;
using Meerkat.Widgets.Server.Views;

namespace Meerkat.Widgets.Server.Settings;

/// <summary>
/// What can be set about the Server widget. The machines and what is watched on each of them are a
/// list, which the widget draws itself in the section above the options; how often they are checked
/// is an option the shell draws.
/// </summary>
public sealed class ServerSettingsPage : IWidgetSettings
{
    private readonly ServerSettingsSource _settingsSource;
    private readonly IServerProbe _probe;
    private readonly MachineRegistry _machines;
    private readonly IOverlayCommands? _commands;
    private ServerSettingsPageViewModel? _viewModel;

    public ServerSettingsPage(ServerSettingsSource settingsSource, IServerProbe probe, MachineRegistry machines, IOverlayCommands? commands = null)
    {
        _commands = commands;
        _settingsSource = settingsSource;
        _probe = probe;
        _machines = machines;

        // A machine entered while the settings are open is offered here right away.
        machines.Changed += (_, _) => _viewModel?.SetMachines(machines.Machines);
    }

    public event EventHandler? Changed;

    public string Description => "When Meerkat warns you about full disks and failed services.";

    public IReadOnlyList<WidgetOption> Options
    {
        get
        {
            // The options are read when the settings open: from here on the page shows what is stored now.
            var page = _viewModel = CreateViewModel();

            return
            [
                new WidgetChoiceOption
                {
                    Title = "Refresh",
                    Hint = "How often the machines are checked: every 15, 30 or 120 seconds. Every check opens an SSH connection.",
                    IsAdvanced = true,
                    Choices = [.. Enum.GetValues<RefreshRate>().Select(rate => new WidgetChoice(rate.ToString(), rate == RefreshRate.Economical ? "Economy" : rate.ToString()))],
                    Default = new ServerWidgetSettings().Refresh.ToString(),
                    Get = () => page.Refresh.ToString(),
                    Set = id => page.Refresh = Enum.Parse<RefreshRate>(id),
                },
            ];
        }
    }

    /// <summary>The machines the widget watches and what it watches on each, which an option cannot say.</summary>
    public Control CreateSection() => new ServerSettingsView { DataContext = _viewModel ??= CreateViewModel() };

    private ServerSettingsPageViewModel CreateViewModel()
    {
        var viewModel = new ServerSettingsPageViewModel(_settingsSource.Current, _machines.Machines, _probe, _commands is null ? null : _commands.OpenMachines);
        viewModel.Changed += (_, _) =>
        {
            _settingsSource.Update(viewModel.ToSettings());
            Changed?.Invoke(this, EventArgs.Empty);
        };
        return viewModel;
    }
}
