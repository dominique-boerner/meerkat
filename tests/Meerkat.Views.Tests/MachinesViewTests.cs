using Avalonia.Controls;
using Meerkat.Abstractions;
using Meerkat.App.SettingsUi;
using Meerkat.Ssh;
using Meerkat.Tests.Server;

namespace Meerkat.Views.Tests;

public sealed class MachinesViewTests
{
    [Fact]
    public Task TheHintToEnterThePasswordAgain_ShowsOnceTheDestinationChanges() => Headless.Run(() =>
    {
        var store = new KeepingStore();
        var registry = new MachineRegistry(store, store);
        var machine = new SshMachine { Name = "Production", Address = "prod.example.org", User = "deploy", Authentication = SshAuthentication.Password };
        registry.Save(machine, "s3cret");
        var page = new MachinesPageViewModel(registry, new FakeSshClient(), []);
        page.EditMachineCommand.Execute(machine);
        var window = new Window { Content = new MachinesView { DataContext = page } };
        window.Show();
        Headless.Settle(window);
        var hint = window.Visible<TextBlock>().SingleOrDefault(text => text.Name == "PasswordAgainHint");
        Assert.Null(hint);

        // The stored password was entered for another address; it is not sent there.
        page.Hostname = "other.example.org";
        Headless.Settle(window);

        hint = window.Visible<TextBlock>().Single(text => text.Name == "PasswordAgainHint");
        Assert.Equal("The stored password belongs to the previous address, port or user. Enter it again.", hint.Text);
        window.Close();
    });

    /// <summary>Keeps what it is given, so that a machine has a stored password.</summary>
    private sealed class KeepingStore : IWidgetSettingsStore, IWidgetSecretStore
    {
        private readonly Dictionary<string, object> _settings = [];
        private readonly Dictionary<string, string> _secrets = [];

        public T Load<T>(string widgetId)
            where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings[widgetId] = settings;

        public string? Read(string key) => _secrets.GetValueOrDefault(key);

        public void Write(string key, string secret) => _secrets[key] = secret;

        public void Delete(string key) => _secrets.Remove(key);
    }
}
