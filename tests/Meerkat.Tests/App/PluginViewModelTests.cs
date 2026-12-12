using System.IO;
using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;
using Meerkat.Platform.Plugins;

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

    // What the author declared stands in the table beside what was found; the row and the full list go by the code alone.
    [Fact]
    public void WhatTheAuthorDeclared_StandsBesideWhatWasFound_AndTheRowStaysAsItWas()
    {
        using var root = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(root.Path, "Acme.Deploys")).FullName;
        File.WriteAllText(
            Path.Combine(folder, "Acme.Deploys.xml"),
            Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Capabilities>" +
            "<Capability Id=\"programs\">Runs kubectl to list the pods.</Capability><Capability Id=\"ssh\">Asks your servers which version runs.</Capability><Capability Id=\"files\">Reads your kubeconfig.</Capability></Capabilities></Plugin>");
        var plugin = Assert.Single(new PluginCatalog([root.Path]).Plugins);
        var found = Found("System.Diagnostics.Process.Start", "System.Net.Http.HttpClient", "Meerkat.Abstractions.Notes.IMeerkatNotes.SearchNotes");

        var card = new PluginViewModel(plugin, found: found);
        var silent = new PluginViewModel(new PluginInfo("Acme.Deploys", folder), found: found);

        // Declared and found: the sentence. Found only: marked. Declared only: listed, and marked as not seen.
        Assert.Equal(["Uses SSH", "Starts programs", "Reads notes"], card.SensitiveReport.Select(line => line.Chip));
        Assert.Equal(["Uses network", "Uses files"], card.QuietReport.Select(line => line.Chip));
        var programs = card.SensitiveReport[1];
        Assert.Equal(("Runs kubectl to list the pods.", false, false, (string?)null), (programs.Declared, programs.IsNotDeclared, programs.IsNotSeen, programs.DeclarationNote));
        var notes = card.SensitiveReport[2];
        Assert.Equal(((string?)null, true, "not declared by the author"), (notes.Declared, notes.IsNotDeclared, notes.DeclarationNote));
        var ssh = card.SensitiveReport[0];
        Assert.Equal(("Asks your servers which version runs.", true, "declared, not seen in the code"), (ssh.Declared, ssh.IsNotSeen, ssh.DeclarationNote));
        Assert.Empty(ssh.Sources);
        Assert.True(card.QuietReport[0].IsNotDeclared);
        Assert.True(card.QuietReport[1].IsNotSeen);

        // The file a plugin brings may leave the declaration out: the entry of the list says it then, as in the question before.
        var entry = PluginDescription.Read(System.Xml.Linq.XElement.Parse(
            Open + "<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Repository>https://example.org/acme</Repository>" +
            "<Capabilities><Capability Id=\"programs\">Runs kubectl to list the pods.</Capability></Capabilities></Plugin>"))!;
        Assert.Equal("Runs kubectl to list the pods.", Installed("<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description>").Declared);

        // What the file itself declares goes first, also where it says the plugin does none of it.
        Assert.Null(Installed("<Id>Acme.Deploys</Id><Name>Deploys</Name><Author>Acme</Author><Description>Says it.</Description><Capabilities />").Declared);

        PluginAbilityLine Installed(string description)
        {
            using var other = new TemporaryDirectory();
            var home = Directory.CreateDirectory(Path.Combine(other.Path, "Acme.Deploys")).FullName;
            File.WriteAllText(Path.Combine(home, "Acme.Deploys.xml"), Open + description + "</Plugin>");
            var installed = Assert.Single(new PluginCatalog([other.Path]).Plugins);
            return new PluginViewModel(installed, listed: entry, found: found).SensitiveReport.Single(line => line.Chip == "Starts programs");
        }

        // The words of the row, their count and the full list are what was found, with or without a declaration.
        Assert.Equal(silent.Abilities.Select(line => line.Chip), card.Abilities.Select(line => line.Chip));
        Assert.Equal(["Starts programs", "Reads notes"], card.SensitiveAbilities.Select(line => line.Chip));
        Assert.Equal(3, card.AbilityChips.Count);
        Assert.Equal("+ 1 more · What Meerkat found", card.AbilityDetailsText);
        Assert.Equal(silent.AbilitiesFullList, card.AbilitiesFullList);

        // A plugin that declares nothing is shown as before: what was found, and no word about a declaration.
        Assert.Equal(silent.Abilities, silent.AbilityReport);
        Assert.All(silent.AbilityReport, line => Assert.Equal(((string?)null, false, false, false), (line.Declared, line.IsNotDeclared, line.IsNotSeen, line.HasDeclarationNote)));

        // What is declared and not found is still to be read, also where nothing was found at all; where nobody looked, nothing is said.
        var unseen = new PluginViewModel(plugin, found: Found());
        Assert.False(unseen.HasAbilities);
        Assert.False(unseen.ShowsAbilities);
        Assert.True(unseen.HasAbilityReport);
        Assert.True(unseen.OffersAbilityDetails);
        Assert.Equal(3, unseen.AbilityReport.Count);
        Assert.Empty(new PluginViewModel(plugin).AbilityReport);
    }

    // A plugin that says nothing of it takes the declaration of the list, as it takes its name from there.
    [Fact]
    public void TheDeclarationOfTheList_IsUsed_WhereThePluginBringsNoDescription()
    {
        using var root = new TemporaryDirectory();
        var plugin = new PluginInfo("Acme.Deploys", root.Path);
        var listed = PluginDescription.Read(System.Xml.Linq.XElement.Parse(
            Open + "<Id>Acme.Deploys</Id><Name>Listed</Name><Author>Acme</Author><Description>Listed.</Description><Capabilities><Capability Id=\"network\">Asks the cluster.</Capability></Capabilities></Plugin>"));

        var card = new PluginViewModel(plugin, listed: listed, found: Found("System.Net.Http.HttpClient"));

        Assert.Equal("Asks the cluster.", Assert.Single(card.AbilityReport).Declared);
    }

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
