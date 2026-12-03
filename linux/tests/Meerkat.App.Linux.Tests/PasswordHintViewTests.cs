using Avalonia.Controls;
using Avalonia.VisualTree;
using Meerkat.App.SettingsUi;
using Meerkat.Ssh;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;
using Meerkat.Tests.Server;

namespace Meerkat.App.Linux.Tests;

/// <summary>The machine form says why a stored password no longer counts.</summary>
public sealed class PasswordHintViewTests
{
    [Fact]
    public Task TheHint_ShowsOnceTheDestinationChanges() => Headless.RunAsync(() =>
    {
        var registry = new MachineRegistry(new InMemoryWidgetSettingsStore(), new InMemorySecretStore());
        var machine = new SshMachine { Name = "build", Address = "build.example.org", Authentication = SshAuthentication.Password };
        registry.Save(machine, "s3cret");
        var viewModel = new MachinesPageViewModel(registry, new FakeSshClient(), []);
        var window = new Window { Content = new MachinesView { DataContext = viewModel }, Width = 600, Height = 600 };
        window.Show();
        viewModel.EditMachineCommand.Execute(machine);
        Headless.Settle(window);
        Assert.False(Hint().IsEffectivelyVisible);

        viewModel.Hostname = "other.example.org";
        Headless.Settle(window);

        Assert.True(Hint().IsEffectivelyVisible);
        window.Close();

        TextBlock Hint() => window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "PasswordAgainHint");
    });
}
