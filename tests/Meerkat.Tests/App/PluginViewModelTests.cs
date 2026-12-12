using System.IO;
using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;

namespace Meerkat.Tests.App;

public sealed class PluginViewModelTests
{
    private const string Open = "<Plugin xmlns=\"https://dominique-boerner.github.io/meerkat/registry/1\">";

    [Fact]
    public void APluginThatSaysWhatItIs_IsCalledByItsName()
    {
        // The sample brings its entry of the registry; its widget is not created here, so nothing of it is in use.
        var plugin = Assert.Single(new PluginCatalog([Path.Combine(AppContext.BaseDirectory, "plugins")]).Plugins);
        var opened = new List<object>();

        var card = new PluginViewModel(plugin, ["an action on reports"])
        {
            Icon = "x",
            ShowSettings = () => opened.Add("settings"),
            OpenFolder = opened.Add,
            OpenUrl = opened.Add,
            ShowLog = () => opened.Add("log"),
        };

        Assert.Equal("Disk", card.Title);
        Assert.Equal("Meerkat.Plugins.Sample", card.Name);
        Assert.Equal("Meerkat.Plugins.Sample · by Dominique Börner", card.Byline);
        Assert.StartsWith("Shows how much of a drive is free.", card.Summary, StringComparison.Ordinal);
        Assert.Equal("Extends Meerkat with an action on reports", card.Adds);
        Assert.Null(card.Problems);
        Assert.Equal("Active", card.State);
        Assert.Equal("x", card.Icon);
        Assert.True(card.CanShowSettings);
        Assert.True(card.CanOpenFolder);
        Assert.True(card.CanOpenRepository);
        Assert.False(card.CanShowLog);

        card.SettingsCommand.Execute(null);
        card.FolderCommand.Execute(null);
        card.RepositoryCommand.Execute(null);

        Assert.Equal(["settings", plugin.Directory, plugin.Description!.Repository!], opened);
    }

    [Fact]
    public void APluginThatSaysNothing_IsCalledByItsFolder_AndTheListMayStandIn()
    {
        using var root = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(root.Path, "Acme.Deploys"));
        var plugin = Assert.Single(new PluginCatalog([root.Path]).Plugins);
        var log = 0;

        var card = new PluginViewModel(plugin) { ShowLog = () => log++ };

        Assert.Equal("Acme.Deploys", card.Title);
        Assert.Null(card.Byline);
        Assert.Null(card.Summary);
        Assert.Null(card.Adds);
        Assert.Contains("Acme.Deploys.dll", card.Problems, StringComparison.Ordinal);
        Assert.Equal(card.Problems, card.Detail);
        Assert.Equal("Not loaded", card.State);
        Assert.Equal(PluginViewModel.DefaultIcon, card.Icon);
        Assert.False(card.CanShowSettings);
        Assert.False(card.CanOpenFolder);
        Assert.False(card.CanOpenRepository);
        Assert.True(card.CanShowLog);
        card.LogCommand.Execute(null);
        card.RepositoryCommand.Execute(null);
        Assert.Equal(1, log);

        // What the list of plugins says about it, as far as it was read.
        var listed = PluginDescription.Read(System.Xml.Linq.XElement.Parse(
            Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Repository>https://example.org/acme</Repository></Plugin>"));
        var named = new PluginViewModel(plugin, listed: listed) { OpenUrl = _ => { } };

        Assert.Equal("Deploys", named.Title);
        Assert.Equal("Acme.Deploys · by Acme", named.Byline);
        Assert.Equal("Says it.", named.Summary);
        Assert.Equal("https://example.org/acme", named.RepositoryTip);
        Assert.True(named.CanOpenRepository);
    }

    // The row of a plugin says what Meerkat found in its code: a word each, and spelled out on request.
    [Fact]
    public void TheRowOfAPlugin_SaysWhatItCanDo_TheSensitiveFirst()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "plugins", "Meerkat.Plugins.Sample");
        var plugin = new PluginCatalog([Path.GetDirectoryName(folder)!]).Plugins.Single(plugin => plugin.Name == "Meerkat.Plugins.Sample");
        var found = Meerkat.Platform.Plugins.PluginFindings.ReadFolder(folder, plugin.Name);

        var card = new PluginViewModel(plugin, found: found);

        Assert.Equal(PluginAbilities.Of(found).Select(ability => ability.Ability.Chip), card.Abilities.Select(line => line.Chip));
        Assert.Equal(card.Abilities.Select(line => line.Chip), card.SensitiveAbilities.Concat(card.QuietAbilities).Select(line => line.Chip));
        Assert.All(card.SensitiveAbilities, line => Assert.True(line.IsSensitive));

        // The row names only what is to be weighed; what nearly every plugin does is a number behind it.
        Assert.Equal(card.HasSensitiveAbilities, card.ShowsAbilities);
        Assert.Equal(card.HasAbilities, card.HasAbilityReport);
        Assert.Equal(card.HasSensitiveAbilities && card.HasQuietAbilities ? $"+ {card.QuietAbilities.Count} more · What Meerkat found" : "What Meerkat found", card.AbilityDetailsText);
        card.ToggleAbilitiesCommand.Execute(null);
        Assert.True(card.ShowsAbilityDetails);
        Assert.Equal("Hide", card.AbilityDetailsText);
        Assert.StartsWith("Found in ", card.AbilitiesNote, StringComparison.Ordinal);

        // Code that could not be read is not code in which nothing was found, and where nobody looked nothing is said.
        var unread = new PluginViewModel(plugin, found: Meerkat.Platform.Plugins.PluginFindings.Unread);
        Assert.True(unread.IsUnchecked);
        Assert.True(unread.ShowsAbilities);
        Assert.False(unread.HasAbilities);
        Assert.False(new PluginViewModel(plugin).ShowsAbilities);
        Assert.False(new PluginViewModel(plugin).HasAbilityReport);

        // Every word of the row begins with what the plugin does.
        Assert.All(PluginAbilities.All, ability => Assert.Matches("^(Reads|Writes|Uses|Starts|Loads|Calls) ", ability.Chip));
    }

    // A plugin in which nothing needs trust has no line in its row; its page offers what Meerkat found alone.
    [Fact]
    public void APluginInWhichNothingNeedsTrust_OffersWhatMeerkatFoundAlone_AndCanFoldItAwayAgain()
    {
        var plugin = Assert.Single(new PluginCatalog([Path.Combine(AppContext.BaseDirectory, "plugins")]).Plugins);
        var common = new PluginViewModel(plugin, found: Found("System.Net.Http.HttpClient"));

        Assert.False(common.HasSensitiveAbilities);
        Assert.False(common.ShowsAbilities);
        Assert.True(common.HasAbilityReport);
        Assert.Equal("What Meerkat found", common.AbilityDetailsText);
        Assert.True(common.OffersAbilityDetails);

        // There are no words the link could stand behind once unfolded, so it stays where it is.
        common.ToggleAbilitiesCommand.Execute(null);
        Assert.True(common.ShowsAbilityDetails);
        Assert.True(common.OffersAbilityDetails);
        Assert.Equal("Hide", common.AbilityDetailsText);

        common.ToggleAbilitiesCommand.Execute(null);
        Assert.False(common.ShowsAbilityDetails);
        Assert.Equal("What Meerkat found", common.AbilityDetailsText);

        // With words the link moves behind them, and the one below gives way.
        var weighed = new PluginViewModel(plugin, found: Found("System.Net.Http.HttpClient", "System.Diagnostics.Process.Start"));
        Assert.True(weighed.ShowsAbilities);
        Assert.Equal("+ 1 more · What Meerkat found", weighed.AbilityDetailsText);
        Assert.True(weighed.OffersAbilityDetails);
        weighed.ToggleAbilitiesCommand.Execute(null);
        Assert.False(weighed.OffersAbilityDetails);
        Assert.Equal("Hide", weighed.AbilityDetailsText);
    }

    private static Meerkat.Platform.Plugins.PluginFindings Found(params string[] calls) =>
        Meerkat.Platform.Plugins.PluginFindings.Of("Acme.Deploys", new Dictionary<string, Meerkat.Platform.Plugins.AssemblyFacts>
        {
            ["Acme.Deploys.dll"] = new("Acme.Deploys", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string>(calls, StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal)),
        });

    [Fact]
    public void WhatThePluginSays_ComesBeforeWhatTheListSays()
    {
        using var root = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(root.Path, "Acme.Deploys")).FullName;
        File.WriteAllText(Path.Combine(folder, "Acme.Deploys.xml"), Open + "<Id>Acme.Deploys</Id><Name>Mine</Name><Author>Me</Author><Description>Mine.</Description></Plugin>");
        var plugin = Assert.Single(new PluginCatalog([root.Path]).Plugins);
        var listed = PluginDescription.Read(System.Xml.Linq.XElement.Parse(
            Open + "<Id>Acme.Deploys</Id><Name>Listed</Name><Author>Acme</Author><Description>Listed.</Description></Plugin>"));

        Assert.Equal("Mine", new PluginViewModel(plugin, listed: listed).Title);
    }
}
