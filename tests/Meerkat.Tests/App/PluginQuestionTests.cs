using Meerkat.App.Plugins;
using Meerkat.App.SettingsUi;
using Meerkat.Platform.Plugins;

namespace Meerkat.Tests.App;

/// <summary>What Meerkat asks before it puts a plugin in place, from what it found in the code.</summary>
public sealed class PluginQuestionTests
{
    private const string Id = "Acme.Kubernetes";

    [Fact]
    public void APluginThatReachesForMuch_SaysItInTwoSteps_AndReminds()
    {
        var question = Question(Found(
            ["Meerkat.Abstractions.Accounts.IMeerkatAccounts", "Meerkat.Abstractions.Accounts.IMeerkatAccounts.Read", "Meerkat.Ssh.SshClient", "System.Diagnostics.Process.Start", "System.Net.Http.HttpClient", "System.IO.File.ReadAllText"],
            library: ["Meerkat.Abstractions.Notes.IMeerkatNotes.SearchNotes"]));

        Assert.Equal("Install “Kubernetes”?", question.Title);
        Assert.Equal("by Acme · 1.2.0", question.Byline);
        Assert.Equal("example.org/acme/k8s", question.RepositoryText);
        Assert.Equal("Meerkat checked its code. It can:", question.Intro);
        Assert.Equal(
            ["Read your accounts and their secrets", "Connect to your machines over SSH", "Start programs on this computer", "Read your notes"],
            question.Sensitive.Select(line => line.Text));
        Assert.Equal(["Connect to the internet and your network", "Read and change files"], question.Quiet.Select(line => line.Text));
        Assert.Equal("Tokens, passwords and keys you entered under Accounts.", question.Sensitive[0].Detail);
        Assert.True(question.HasBoth);
        Assert.True(question.Warns);
        Assert.True(question.IsNeeded);
        Assert.Equal(("Install", "Cancel"), (question.ConfirmText, question.CancelText));
        Assert.All(question.Sensitive.Concat(question.Quiet), line => Assert.False(line.IsNew));

        // What the plugin itself refers to is named; of a library it brings, the file.
        Assert.Equal("IMeerkatAccounts · Read" + Environment.NewLine + "in the plugin's code", question.Details[0].Evidence);
        Assert.EndsWith("in Acme.Library.dll, a library it ships", question.Details.Single(line => line.Chip == "Reads notes").Evidence, StringComparison.Ordinal);
        Assert.False(question.ShowsDetails);
        question.ToggleDetailsCommand.Execute(null);
        Assert.Equal((true, "Hide what Meerkat found"), (question.ShowsDetails, question.DetailsText));
    }

    [Fact]
    public void APluginThatReachesForLittle_StaysQuiet()
    {
        var question = Question(Found(["System.Net.Http.HttpClient.SendAsync"]));

        Assert.Empty(question.Sensitive);
        Assert.Equal("Connect to the internet and your network", Assert.Single(question.Quiet).Text);
        Assert.False(question.Warns);
        Assert.False(question.HasBoth);
        Assert.True(question.IsNeeded);

        var nothing = Question(Found([]));
        Assert.Equal("Meerkat checked its code and found nothing of what it looks for.", nothing.Intro);
        Assert.False(nothing.HasDetails);
        Assert.False(nothing.Warns);
    }

    [Fact]
    public void CodeThatCouldNotBeRead_IsSaidApartFromCodeInWhichNothingWasFound()
    {
        var question = Question(PluginFindings.Unread);

        Assert.False(question.WasRead);
        Assert.Equal("Meerkat could not check its code, so it cannot say what this plugin can do.", question.Intro);
        Assert.True(question.Warns);
        Assert.True(question.IsNeeded);
        Assert.Empty(question.Sensitive.Concat(question.Quiet));

        // Also for an update: what cannot be read is never taken for no more than before.
        Assert.True(Question(PluginFindings.Unread, installed: Found(["System.Net.Http.HttpClient"])).IsNeeded);
    }

    [Fact]
    public void AnUpdate_AsksOnlyAboutWhatIsNew_AndNotAtAllWhenNothingIs()
    {
        var before = Found(["System.Net.Http.HttpClient", "System.Diagnostics.Process.Start"]);

        Assert.False(Question(before, installed: before).IsNeeded);
        Assert.False(Question(Found(["System.Net.Http.HttpClient"]), installed: before).IsNeeded);

        var question = Question(
            Found(["System.Net.Http.HttpClient", "System.Diagnostics.Process.Start", "System.Runtime.Loader.AssemblyLoadContext"], imports: ["kernel32!OpenProcess"]),
            installed: before);

        Assert.True(question.IsNeeded);
        Assert.Equal("Update “Kubernetes” to 1.2.0?", question.Title);
        Assert.Equal("by Acme", question.Byline);
        Assert.Equal("This version can do more than the one you have:", question.Intro);
        Assert.Equal(["Call native code", "Load more code while it runs"], question.Sensitive.Select(line => line.Text));
        Assert.All(question.Sensitive, line => Assert.True(line.IsNew));
        Assert.Empty(question.Quiet);
        Assert.True(question.OffersAll);
        Assert.Equal("kernel32!OpenProcess" + Environment.NewLine + "in the plugin's code", question.Details.Single(line => line.Chip == "Calls native code").Evidence);

        question.ShowAllCommand.Execute(null);

        Assert.False(question.OffersAll);
        Assert.Equal(["Start programs on this computer", "Call native code", "Load more code while it runs"], question.Sensitive.Select(line => line.Text));
        Assert.False(question.Sensitive[0].IsNew);
        Assert.Equal("Connect to the internet and your network", Assert.Single(question.Quiet).Text);
    }

    [Fact]
    public async Task TheAnswer_IsWhatTheUserChose()
    {
        var yes = Question(Found([]));
        var no = Question(Found([]));
        var opened = 0;
        var asks = new PluginQuestionViewModel("Kubernetes", null, "by Acme", null, Found([]), null, () => opened++);

        yes.ConfirmCommand.Execute(null);
        no.CancelCommand.Execute(null);
        asks.OpenCommand.Execute(null);

        Assert.True(await yes.Answer);
        Assert.False(await no.Answer);
        Assert.False(asks.Answer.IsCompleted);
        Assert.Equal((1, false, "by Acme"), (opened, asks.HasRepository, asks.Byline));
    }

    // Every kind Meerkat looks for is either said to the user or left out on purpose.
    [Fact]
    public void EveryKindThatIsLookedFor_IsSaidToTheUser_OrIsOneOfTheTwoThatOnlyAdd()
    {
        var said = PluginAbilities.All.SelectMany(ability => ability.Kinds).ToList();

        Assert.Equal(said.Count, said.Distinct().Count());
        Assert.Equal(
            [PluginFindings.NoteMenu, PluginFindings.ReportActions],
            PluginFindings.Kinds.Select(kind => kind.Id).Except(said).Order(StringComparer.Ordinal));
    }

    private static PluginQuestionViewModel Question(PluginFindings found, PluginFindings? installed = null) =>
        new("Kubernetes", "1.2.0", "by Acme", "https://example.org/acme/k8s", found, installed, () => { });

    private static PluginFindings Found(string[] calls, string[]? library = null, string[]? imports = null)
    {
        var assemblies = new Dictionary<string, AssemblyFacts> { [Id + ".dll"] = Facts(calls, imports ?? []) };
        if (library is not null)
        {
            assemblies["Acme.Library.dll"] = Facts(library, []);
        }

        return PluginFindings.Of(Id, assemblies);
    }

    private static AssemblyFacts Facts(string[] calls, string[] imports) =>
        new("Acme", new Version(1, 0), new Dictionary<string, Version>(), new HashSet<string>(calls, StringComparer.Ordinal), new HashSet<string>(imports, StringComparer.Ordinal));
}
