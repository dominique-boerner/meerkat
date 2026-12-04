using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.App.Security;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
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
        PasswordAgain(),
    ];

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
