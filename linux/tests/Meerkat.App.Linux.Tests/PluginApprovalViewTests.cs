using Avalonia.Controls;
using Avalonia.VisualTree;
using Meerkat.App.Diagnostics;
using Meerkat.App.Hotkeys;
using Meerkat.App.Interop;
using Meerkat.App.Overlay;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.Startup;
using Meerkat.Platform.Remote;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Meerkat.App.Linux.Tests;

/// <summary>The buttons of the settings that approve a plugin, as the shell wires them up.</summary>
public sealed class PluginApprovalViewTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private bool _isShutDown;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public Task APlugin_IsApprovedAndMeerkatRestartedFromTheSettings() => Headless.RunAsync(async () =>
    {
        var plugins = _folder.Combine("plugins");
        var plugin = Directory.CreateDirectory(Path.Combine(plugins, "Acme.Deploys")).FullName;
        File.WriteAllText(Path.Combine(plugin, "Acme.Deploys.dll"), "never loaded while it waits");
        var approvalsFile = _folder.Combine("approvals.json");
        var errorLog = new ErrorLog(_folder.Combine("error.log"));
        var restart = new ApplicationRestart();

        var services = App.CreateServices(new AppHost(errorLog, restart, new RemoteCommandQueue()), () => _isShutDown = true);
        services.RemoveAll<Meerkat.Abstractions.IOverlayWidget>();
        services.AddSingleton(_ => new SettingsService(_folder.Combine("settings.json")));
        services.AddSingleton<IWindowSystem>(new FakeWindowSystem());
        services.AddSingleton(_ => new HotkeyService(new FakeShortcuts(), errorLog, action => Avalonia.Threading.Dispatcher.UIThread.Post(action)));
        services.AddSingleton<IAutostart>(new FakeAutostartSwitch());
        services.AddSingleton<Meerkat.Abstractions.IWidgetSecretStore>(new Meerkat.Tests.Git.InMemorySecretStore());
        services.AddSingleton(_ => new PluginCatalog([plugins], errorLog, new PluginApprovals(approvalsFile, errorLog)));
        await using var provider = services.BuildServiceProvider();
        var shell = provider.GetRequiredService<OverlayShell>();
        await shell.StartAsync();

        provider.GetRequiredService<OverlayCommands>().OpenSettings();
        var window = shell.SettingsWindow!;
        Headless.Settle(window);
        Assert.True(Button("ApprovePlugin").IsVisible);
        Assert.False(Button("RevokePlugin").IsVisible);
        Assert.False(Button("RestartForPlugin").IsVisible);

        Click(Button("ApprovePlugin"));

        Assert.False(Button("ApprovePlugin").IsVisible);
        Assert.True(Button("RevokePlugin").IsVisible);
        Assert.True(Button("RestartForPlugin").IsVisible);
        Assert.NotNull(new PluginApprovals(approvalsFile).Find(plugin));

        Click(Button("RestartForPlugin"));
        for (var attempt = 0; attempt < 500 && !_isShutDown; attempt++)
        {
            await Task.Delay(10);
            Headless.Settle();
        }

        Assert.True(_isShutDown);
        Assert.True(restart.IsRequested);

        Button Button(string name) => window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == name);

        void Click(Button button)
        {
            button.BringIntoView();
            Headless.Settle(window);
            Headless.Click(window, button);
        }
    });

    [Fact]
    public Task TheApplication_KeepsApprovals() => Headless.RunAsync(() =>
    {
        var errorLog = new ErrorLog(_folder.Combine("error.log"));
        var services = App.CreateServices(new AppHost(errorLog, new ApplicationRestart(), new RemoteCommandQueue()), () => { });
        using var provider = services.BuildServiceProvider();

        Assert.True(provider.GetRequiredService<PluginCatalog>().CanApprove);
    });
}
