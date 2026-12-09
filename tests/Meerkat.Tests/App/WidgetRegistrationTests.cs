using System.IO;
using Meerkat.Abstractions;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;
using Meerkat.Widgets.Docker;
using Meerkat.Widgets.Git;
using Meerkat.Widgets.Notes;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Server;
using Meerkat.Widgets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Tests.App;

/// <summary>
/// The widgets that come with Meerkat register what they need themselves. A registration that is missing
/// or asks for something the shell does not provide would only show when Meerkat starts.
/// </summary>
public sealed class WidgetRegistrationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));
    private readonly InMemoryWidgetSettingsStore _settings = new();
    private readonly ServiceProvider _services;

    public WidgetRegistrationTests()
    {
        // The notes would otherwise be looked for in the documents of whoever runs the tests.
        _settings.Save(NotesWidget.WidgetId, new NotesWidgetSettings { Directory = Path.Combine(_directory, "Notes") });

        // What the shell provides, and nothing else. The overlay stays hidden, so no widget asks anything.
        var services = new ServiceCollection();
        services.AddSingleton<IWidgetSettingsStore>(_settings);
        services.AddSingleton<IWidgetSecretStore>(new InMemorySecretStore());
        services.AddSingleton<IOverlayState>(new FakeOverlayState());
        services.AddSingleton<IOverlayCommands>(new FakeOverlayCommands());
        services.AddDockerWidget();
        services.AddGitWidget();
        services.AddServerWidget();
        services.AddServicesWidget();
        services.AddNotesWidget();
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }

    public void Dispose()
    {
        _services.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void EveryWidget_CanBeCreatedFromWhatTheShellProvides()
    {
        var widgets = _services.GetServices<IOverlayWidget>().ToList();

        // In the order they are registered, which is the order of the panel until the user changes it.
        Assert.Equal(
            [("docker", "Docker"), ("git", "Git"), ("server", "Server"), ("services", "Services"), ("notes", "Notes")],
            widgets.Select(widget => (widget.Id, widget.Title)));
        Assert.Equal(
            [DockerWidget.WidgetId, GitWidget.WidgetId, ServerWidget.WidgetId, ServicesWidget.WidgetId, NotesWidget.WidgetId],
            widgets.Select(widget => widget.Id));
        // Every widget of Meerkat says what can be set about it; none draws its settings page itself any more.
        Assert.All(widgets, widget => Assert.NotNull(widget.Settings));
        Assert.All(widgets, widget => Assert.False(string.IsNullOrEmpty(widget.Icon)));
    }

    [Fact]
    public void TheMachines_AreOneListForAllWidgets()
    {
        // Docker and Server both reach machines over SSH; each registers the list, and the first one wins.
        Assert.Single(_services.GetServices<MachineRegistry>());
        Assert.Single(_services.GetServices<ISshClient>());
        Assert.Same(_services.GetRequiredService<MachineRegistry>(), _services.GetRequiredService<MachineRegistry>());
    }

    [Fact]
    public async Task AWidgetThatIsNotSetUpYet_StartsAndStopsWithoutReportingAnything()
    {
        // Docker is left out: started, it would ask the Docker of the machine the tests run on.
        var widgets = _services.GetServices<IOverlayWidget>().Where(widget => widget.Id != DockerWidget.WidgetId).ToList();
        var changes = 0;
        EventHandler onChanged = (_, _) => changes++;

        foreach (var widget in widgets)
        {
            widget.StatusChanged += onChanged;
            await widget.StartAsync(CancellationToken.None);
        }

        // A fresh installation shows no figures, no warnings and nothing to act on for servers and services.
        Assert.All(widgets, widget => Assert.Null(widget.Status));
        Assert.All(widgets, widget => Assert.Empty(widget.Alerts));
        Assert.Empty(widgets.Single(widget => widget.Id == ServerWidget.WidgetId).Actions);
        Assert.Empty(widgets.Single(widget => widget.Id == ServicesWidget.WidgetId).Actions);
        Assert.Empty(widgets.Single(widget => widget.Id == GitWidget.WidgetId).Actions);

        foreach (var widget in widgets)
        {
            await widget.StopAsync(CancellationToken.None);
            widget.StatusChanged -= onChanged;
        }
    }

    [Fact]
    public void TheDockerWidget_OffersItsActionsBeforeItWasStarted()
    {
        var docker = _services.GetServices<IOverlayWidget>().Single(widget => widget.Id == DockerWidget.WidgetId);

        // The action search may ask at any time; with no Docker asked yet, the actions have nothing to choose from.
        Assert.Null(docker.Status);
        Assert.Empty(docker.Alerts);
        Assert.All(docker.Actions.Where(action => action.Targets is not null), action => Assert.Empty(action.Targets!()));
    }
}
