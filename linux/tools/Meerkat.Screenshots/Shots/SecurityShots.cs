using Avalonia.Controls;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.App.Plugins;
using Meerkat.App.Security;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.App.Updates;
using Meerkat.Ssh;

namespace Meerkat.Screenshots.Shots;

/// <summary>Where Meerkat asks the user before it trusts something.</summary>
internal sealed class SecurityShots : IShots
{
    public IEnumerable<Shot> Shots() =>
    [
        new("security-hostkey-dialog", () => new HostKeyWindow(
            "build.example.org, port 2222,",
            ["ssh-ed25519 SHA256:OQ8c8uEoqRfFsq88dVrKoC9I0eSDzipM+D5umO6RqyU"]))
        {
            Width = 540,
        },
        PluginSettings(),
        PasswordAgain(),
    ];

    // One plugin that was never approved, one whose files changed, and one that was approved just now.
    private static Shot PluginSettings() =>
        new("security-plugin-approval", () =>
        {
            var folder = Directory.CreateTempSubdirectory("meerkat-shots-").FullName;
            var plugins = Path.Combine(folder, "plugins");
            var approvals = new PluginApprovals(Path.Combine(folder, "approvals.json"));
            foreach (var name in new[] { "Acme.Deploys", "Acme.Reviews", "Acme.Timer" })
            {
                var directory = Directory.CreateDirectory(Path.Combine(plugins, name)).FullName;
                File.Copy(typeof(IOverlayWidget).Assembly.Location, Path.Combine(directory, name + ".dll"));
            }

            var changed = Path.Combine(plugins, "Acme.Reviews");
            approvals.Approve(changed, PluginFiles.Hash(changed));
            File.WriteAllText(Path.Combine(changed, "added-later.dll"), "new");

            var catalog = new PluginCatalog([plugins], approvals: approvals);
            var rows = catalog.Plugins.Select(plugin => new PluginViewModel(plugin, catalog)).ToList();
            rows.Single(row => row.Name == "Acme.Timer").ApproveCommand.Execute(null);

            var viewModel = new SettingsViewModel(
                new SettingsService(Path.Combine(folder, "settings.json")),
                [new MonitorOption(null, "Primary monitor")],
                [],
                new UpdateViewModel(),
                plugins: rows,
                canHideFromScreenCapture: false);
            return new SettingsWindow { DataContext = viewModel };
        })
        {
            Width = 820,
            Height = 560,
            Prepare = window =>
            {
                window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Open plugins folder")).BringIntoView();
                return Task.CompletedTask;
            },
        };

    private static Shot PasswordAgain()
    {
        MachinesPageViewModel? viewModel = null;
        SshMachine? machine = null;
        return new Shot("security-password-again", () =>
        {
            var folder = Directory.CreateTempSubdirectory("meerkat-shots-").FullName;
            var registry = new MachineRegistry(new SettingsService(Path.Combine(folder, "settings.json")), new Secrets());
            machine = new SshMachine { Name = "build server", Address = "build.example.org", User = "deploy", Authentication = SshAuthentication.Password };
            registry.Save(machine, "not shown anywhere");
            viewModel = new MachinesPageViewModel(registry, new OpenSshClient(), []);
            return new MachinesView { DataContext = viewModel };
        })
        {
            Width = 620,
            Prepare = _ =>
            {
                viewModel!.EditMachineCommand.Execute(machine);
                viewModel.Hostname = "other.example.org";
                return Task.CompletedTask;
            },
        };
    }

    private sealed class Secrets : IWidgetSecretStore
    {
        private readonly Dictionary<string, string> _values = [];

        public string? Read(string key) => _values.GetValueOrDefault(key);

        public void Write(string key, string secret) => _values[key] = secret;

        public void Delete(string key) => _values.Remove(key);
    }
}
