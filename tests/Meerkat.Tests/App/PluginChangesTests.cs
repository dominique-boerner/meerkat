using System.IO;
using Meerkat.App.Plugins;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;

namespace Meerkat.Tests.App;

public sealed class PluginChangesTests : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private string Plugins => Path.Combine(_root.Path, "plugins");

    [Fact]
    public void WhatWaitsToBeRemoved_GoesWhenMeerkatStarts()
    {
        var gone = Install("Acme.Deploys");
        var kept = Install("Acme.Printer");
        var settings = Settings();
        settings.Current.PluginsToRemove = ["acme.deploys", "Never.There"];
        settings.Current.DisabledPlugins = ["Acme.Deploys", "Acme.Printer"];

        PluginChanges.Apply(settings, Plugins);

        Assert.False(Directory.Exists(gone));
        Assert.True(Directory.Exists(kept));
        Assert.Empty(settings.Current.PluginsToRemove);

        // What was noted about a plugin that is gone is gone with it; the other one stays switched off.
        Assert.Equal(["Acme.Printer"], settings.Current.DisabledPlugins);

        // And it is stored, so that nothing is removed twice.
        Assert.Empty(new SettingsService(settings.FilePath).Current.PluginsToRemove);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../outside")]
    [InlineData(@"..\outside")]
    [InlineData("Acme.Deploys/bin")]
    [InlineData("")]
    [InlineData(" ")]
    public void ANameThatIsNoFolderOfThePlugins_RemovesNothing(string name)
    {
        var plugin = Install("Acme.Deploys");
        var outside = Directory.CreateDirectory(Path.Combine(_root.Path, "outside")).FullName;
        var settings = Settings();
        settings.Current.PluginsToRemove = [name];

        PluginChanges.Apply(settings, Plugins);

        Assert.True(Directory.Exists(plugin));
        Assert.True(Directory.Exists(outside));
        Assert.True(Directory.Exists(Plugins));
        Assert.Empty(settings.Current.PluginsToRemove);
        Assert.False(PluginChanges.IsPluginName(name));
    }

    [Fact]
    public void NothingToRemove_LeavesTheSettingsAlone()
    {
        var settings = Settings();

        PluginChanges.Apply(settings, Plugins);

        Assert.False(File.Exists(settings.FilePath));
        Assert.True(PluginChanges.IsPluginName("Acme.Deploys"));
    }

    [Fact]
    public void APluginThatIsSwitchedOff_IsFoundAndNotLoaded()
    {
        var sample = Path.Combine(AppContext.BaseDirectory, "plugins");

        var plugin = Assert.Single(new PluginCatalog([sample], disabled: ["meerkat.plugins.sample"]).Plugins);

        Assert.True(plugin.IsDisabled);
        Assert.Empty(plugin.Problems);
        Assert.Empty(plugin.Widgets);

        // What it is and which version lies there is known all the same.
        Assert.Equal("Disk", plugin.Description?.Name);
        Assert.NotNull(plugin.Version);
        Assert.Equal(Assert.Single(new PluginCatalog([sample]).Plugins).Version, plugin.Version);

        var card = new PluginViewModel(plugin);
        Assert.Equal("Off", card.State);
        Assert.True(card.IsOff);
        Assert.False(card.IsEnabled);
        Assert.False(card.HasProblem);
    }

    [Fact]
    public void Switching_IsNoted_AndWaitsForTheRestart()
    {
        var plugin = Assert.Single(new PluginCatalog([Path.Combine(AppContext.BaseDirectory, "plugins")]).Plugins);
        var noted = new List<bool>();
        var card = new PluginViewModel(plugin) { SetEnabled = noted.Add };
        Assert.True(card.CanSwitch);
        Assert.True(card.IsEnabled);
        Assert.False(card.NeedsRestart);
        Assert.Null(card.RestartNote);

        card.IsEnabled = false;

        Assert.Equal([false], noted);
        Assert.True(card.NeedsRestart);
        Assert.Equal("Is switched off when Meerkat restarts.", card.RestartNote);

        // Back to what this Meerkat loaded: nothing waits any more.
        card.IsEnabled = true;

        Assert.Equal([false, true], noted);
        Assert.False(card.NeedsRestart);
        Assert.False(new PluginViewModel(plugin).CanSwitch);
    }

    [Fact]
    public void Removing_AsksFirst_AndCanBeTakenBack()
    {
        Install("Acme.Deploys");
        var plugin = Assert.Single(new PluginCatalog([Plugins]).Plugins);
        var noted = new List<bool>();
        var card = new PluginViewModel(plugin) { SetRemoval = noted.Add };
        Assert.True(card.CanAskToRemove);

        card.RemoveCommand.Execute(null);

        Assert.True(card.IsConfirmingRemoval);
        Assert.False(card.CanAskToRemove);
        Assert.StartsWith("Remove Acme.Deploys?", card.RemovalQuestion, StringComparison.Ordinal);
        Assert.Empty(noted);

        card.CancelRemovalCommand.Execute(null);
        Assert.False(card.IsConfirmingRemoval);
        Assert.Empty(noted);

        card.RemoveCommand.Execute(null);
        card.ConfirmRemovalCommand.Execute(null);

        Assert.Equal([true], noted);
        Assert.True(card.IsRemovalPending);
        Assert.True(card.NeedsRestart);
        Assert.Equal("Is removed when Meerkat restarts.", card.RestartNote);
        Assert.False(card.CanAskToRemove);

        card.KeepPluginCommand.Execute(null);

        Assert.Equal([true, false], noted);
        Assert.False(card.IsRemovalPending);
        Assert.False(card.NeedsRestart);
    }

    [Fact]
    public void APluginTheUserDidNotInstall_CannotBeRemoved()
    {
        Install("Acme.Deploys");
        var card = new PluginViewModel(Assert.Single(new PluginCatalog([Plugins]).Plugins));

        card.RemoveCommand.Execute(null);
        card.ConfirmRemovalCommand.Execute(null);
        card.KeepPluginCommand.Execute(null);

        Assert.False(card.CanRemove);
        Assert.False(card.CanAskToRemove);
        Assert.False(card.IsConfirmingRemoval);
        Assert.False(card.IsRemovalPending);
    }

    [Fact]
    public void WhatWaitsForTheRestart_IsKnownWhenTheSettingsOpenAgain()
    {
        Install("Acme.Deploys");
        var plugin = Assert.Single(new PluginCatalog([Plugins]).Plugins);

        var card = new PluginViewModel(plugin) { SetRemoval = _ => { }, IsRemovalPending = true };

        Assert.True(card.NeedsRestart);
        Assert.False(card.CanAskToRemove);
    }

    private string Install(string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Plugins, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "something of the plugin");
        return folder;
    }

    private SettingsService Settings() => new(Path.Combine(_root.Path, "settings.json"));
}
