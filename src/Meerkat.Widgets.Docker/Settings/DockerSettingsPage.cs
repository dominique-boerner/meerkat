using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Widgets.Docker.Containers;
using Meerkat.Widgets.Docker.Security;
using Meerkat.Widgets.Docker.Views;

namespace Meerkat.Widgets.Docker.Settings;

/// <summary>
/// What can be set about the Docker widget. Most of it is options the shell draws; the machines, the
/// scanner of this computer and the vulnerabilities that are ignored are lists, which the widget draws
/// itself in the section above the options.
/// </summary>
public sealed class DockerSettingsPage : IWidgetSettings
{
    private const string DefaultDistributionId = "";

    private readonly DockerSettingsSource _settingsSource;
    private readonly IWslDistributionCatalog _distributionCatalog;
    private readonly MachineRegistry _machines;
    private readonly IDockerShellFactory? _shells;
    private readonly ISshClient _ssh;
    private readonly IOverlayCommands? _commands;
    private DockerSettingsPageViewModel? _viewModel;

    // What WSL knew when it was last asked. The answers to a choice are fixed once the settings are
    // open, so the distributions are asked for ahead of that and not while the page is shown.
    private IReadOnlyList<string> _distributions = [];

    public DockerSettingsPage(
        DockerSettingsSource settingsSource,
        IWslDistributionCatalog distributionCatalog,
        MachineRegistry machines,
        IDockerShellFactory? shells,
        ISshClient ssh,
        IOverlayCommands? commands = null)
    {
        _commands = commands;
        _settingsSource = settingsSource;
        _distributionCatalog = distributionCatalog;
        _machines = machines;
        _shells = shells;
        _ssh = ssh;

        // A machine entered while the settings are open is offered here right away.
        machines.Changed += (_, _) => _viewModel?.SetMachines(machines.Machines);
        Distributions = LoadDistributionsAsync();
    }

    public event EventHandler? Changed;

    public string Description => "Which containers Meerkat watches and when it warns you about images.";

    public string OptionsTitle => "Image scan";

    /// <summary>Done once WSL was asked for its distributions, whatever it answered.</summary>
    public Task Distributions { get; private set; }

    public IReadOnlyList<WidgetOption> Options
    {
        get
        {
            // The options are read when the settings open: from here on the page shows what is stored now.
            var page = _viewModel = CreateViewModel();
            var defaults = new DockerWidgetSettings();
            bool Scans() => page.ScanLocalImages || page.Machines.Any(machine => machine.ScanImages);

            // What WSL knows may have changed; the next time the settings open it is offered.
            Distributions = LoadDistributionsAsync();

            return
            [
                new WidgetToggleOption
                {
                    Title = "Scan images",
                    Hint = "Finds known vulnerabilities in the images of this computer, with Trivy. Other machines are set one by one above.",
                    Default = defaults.Security.ScanLocalImages,
                    Get = () => page.ScanLocalImages,
                    Set = value => page.ScanLocalImages = value,
                },
                new WidgetChoiceOption
                {
                    Title = "Report from",
                    Hint = "You are told about a vulnerability from this severity on. All of them are listed on the Docker page.",
                    IsAvailable = Scans,
                    Choices = [.. page.Thresholds.Select(option => new WidgetChoice(option.Threshold.ToString(), option.DisplayName))],
                    Default = defaults.Security.ReportFrom.ToString(),
                    Get = () => page.SelectedThreshold.Threshold.ToString(),
                    Set = id => page.SelectedThreshold = page.Thresholds.First(option => option.Threshold.ToString() == id),
                },
                new WidgetChoiceOption
                {
                    Title = "WSL distribution",
                    Hint = "The distribution whose Docker is the one of this computer.",
                    IsAdvanced = true,

                    // Only where the Docker of this computer is reached through a distribution, and there is more than one to choose from.
                    IsAvailable = () => page.OffersDistributionChoice && page.Distributions.Count > 1,
                    Choices = [.. page.Distributions.Select(option => new WidgetChoice(option.Name ?? DefaultDistributionId, option.DisplayName))],
                    Default = DefaultDistributionId,
                    Get = () => page.SelectedDistribution.Name ?? DefaultDistributionId,
                    Set = id => page.SelectedDistribution = page.Distributions.First(option => (option.Name ?? DefaultDistributionId) == id),
                },
                new WidgetChoiceOption
                {
                    Title = "Refresh",
                    Hint = "How often Docker is asked. Other machines are asked less often, because every request opens an SSH connection.",
                    IsAdvanced = true,
                    Choices = [.. Enum.GetValues<RefreshRate>().Select(rate => new WidgetChoice(rate.ToString(), rate == RefreshRate.Economical ? "Economy" : rate.ToString()))],
                    Default = defaults.Refresh.ToString(),
                    Get = () => page.Refresh.ToString(),
                    Set = id => page.Refresh = Enum.Parse<RefreshRate>(id),
                },
                new WidgetTextOption
                {
                    Title = "Scan daily at",
                    Hint = "The time of day of the scan, as hours and minutes. Images that are new are scanned when they are found.",
                    IsAdvanced = true,
                    IsAvailable = Scans,
                    IsCode = true,
                    Placeholder = defaults.Security.DailyScanTime,
                    Default = defaults.Security.DailyScanTime,
                    Get = () => page.DailyScanTime,
                    Set = text =>
                    {
                        if (!DockerSecuritySettings.TryParseTime(text, out var time))
                        {
                            return DockerSettingsPageViewModel.NoTime;
                        }

                        // As it is stored, so that "9:05" reads "09:05" once the field is left.
                        page.DailyScanTime = time.ToString("HH:mm", CultureInfo.InvariantCulture);
                        return null;
                    },
                },
                new WidgetToggleOption
                {
                    Title = "Only vulnerabilities with a fix",
                    Hint = "Hides what you cannot act on yet.",
                    IsAdvanced = true,
                    IsAvailable = Scans,
                    Default = defaults.Security.OnlyFixable,
                    Get = () => page.OnlyFixable,
                    Set = value => page.OnlyFixable = value,
                },
                new WidgetToggleOption
                {
                    Title = "Do not scan this computer on battery power",
                    Hint = "A scan takes processor time for a while.",
                    IsAdvanced = true,
                    IsAvailable = () => page.ScanLocalImages,
                    Default = defaults.Security.SkipOnBattery,
                    Get = () => page.SkipOnBattery,
                    Set = value => page.SkipOnBattery = value,
                },
            ];
        }
    }

    /// <summary>The machines, the scanner of this computer and what is ignored, which the options above cannot say.</summary>
    public Control CreateSection() => new DockerSettingsView { DataContext = _viewModel ??= CreateViewModel() };

    private DockerSettingsPageViewModel CreateViewModel()
    {
        var viewModel = new DockerSettingsPageViewModel(
            _settingsSource.Current,
            _machines.Machines,
            _shells,
            machine => new SshContainerProvider(_ssh, () => _machines.GetTarget(machine)).CheckAsync(CancellationToken.None),
            _commands is null ? null : _commands.OpenMachines);
        viewModel.OfferDistributions(_distributions);
        viewModel.Changed += (_, _) =>
        {
            _settingsSource.Update(viewModel.ToSettings());

            // The section may have changed what an option shows or whether it is there, such as the first machine that is scanned.
            Changed?.Invoke(this, EventArgs.Empty);
        };
        return viewModel;
    }

    private async Task LoadDistributionsAsync()
    {
        try
        {
            _distributions = await _distributionCatalog.ListAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // Without WSL there is the default and the configured distribution, and no choice is offered.
        }
    }
}
