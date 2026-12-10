using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;
using Meerkat.App.SettingsUi;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Git;

namespace Meerkat.Tests.App;

/// <summary>The settings page the shell draws from the options a widget describes.</summary>
public sealed class WidgetOptionsTests
{
    private readonly Scanner _scanner = new();

    [Fact]
    public void Page_ShowsWhatMostSetAtOnce_AndFoldsAwayWhatFewChange()
    {
        var page = new WidgetOptionsViewModel(_scanner);

        Assert.Equal(["Scan images", "Refresh"], page.Options.Select(row => row.Title));
        Assert.Equal(["Warn from", "Scan at", "Only fixable"], page.AdvancedOptions.Select(row => row.Title));
        Assert.Equal("Looks for known vulnerabilities.", page.Options[0].Hint);

        // The heading is in capitals, as those of a section are.
        Assert.Equal("SCAN", page.OptionsTitle);
        Assert.True(page.HasOptionsTitle);
        Assert.False(new WidgetOptionsViewModel(new Scanner { OptionsTitle = null }).HasOptionsTitle);
        Assert.True(page.HasOptions);
        Assert.True(page.HasAdvancedOptions);
        Assert.False(page.HasSection);
        Assert.True(page.HasContent);
        Assert.False(page.Advanced.IsOpen);
        Assert.Equal("(3)", page.Advanced.CountText);
        Assert.Null(page.Advanced.ChangedText);
    }

    [Fact]
    public void ASwitch_StoresAtOnce_AndDecidesWhichOptionsAreThere()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var scan = Assert.IsType<ToggleRowViewModel>(page.Options[0]);
        var threshold = page.AdvancedOptions[0];
        var told = new List<string?>();
        threshold.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        Assert.True(scan.Value);
        Assert.True(threshold.IsAvailable);

        scan.Value = false;

        // The details of what is switched off are left out, and the fold counts what is left.
        Assert.False(_scanner.Scan);
        Assert.False(threshold.IsAvailable);
        Assert.NotEmpty(told);
        Assert.False(page.HasAdvancedOptions);
        Assert.Equal("(0)", page.Advanced.CountText);

        // Setting it to what it is asks nothing of the widget.
        var stored = _scanner.Stored;
        scan.Value = false;
        Assert.Equal(stored, _scanner.Stored);
    }

    [Fact]
    public void AChoice_IsDrawnSideBySideForFewAnswers_AndAsAListForMore()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var refresh = Assert.IsType<ChoiceRowViewModel>(page.Options[1]);
        var threshold = Assert.IsType<ChoiceRowViewModel>(page.AdvancedOptions[0]);
        Assert.True(refresh.IsSideBySide);
        Assert.True(threshold.IsList);
        Assert.Equal([false, true, false], refresh.Choices.Select(choice => choice.IsSelected));

        // An answer only reacts to being chosen; that the others are not follows from it.
        refresh.Choices[0].IsSelected = true;
        refresh.Choices[1].IsSelected = false;

        Assert.Equal("fast", _scanner.Refresh);
        Assert.Equal([true, false, false], refresh.Choices.Select(choice => choice.IsSelected));

        threshold.Selected = threshold.Choices[3];
        Assert.Equal("critical", _scanner.Threshold);
        Assert.Equal("Critical", threshold.Selected?.Title);

        // A list that is rebuilt reports nothing in between, which is not an answer.
        threshold.Selected = null;
        Assert.Equal("critical", _scanner.Threshold);
    }

    [Fact]
    public void WhatIsTyped_IsHandedOverWhenTheFieldIsLeft_AndStaysThereWhenItIsRefused()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var time = Assert.IsType<TextRowViewModel>(page.AdvancedOptions[1]);
        Assert.Equal(("03:00", "hh:mm", true), (time.Text, time.Placeholder, time.IsCode));

        time.Text = "half past three";
        Assert.Equal("03:00", _scanner.Time);
        time.CommitCommand.Execute(null);

        Assert.Equal("03:00", _scanner.Time);
        Assert.Equal("Enter the time as hh:mm.", time.Error);
        Assert.True(time.HasError);

        // Another option changing does not take away what is being corrected.
        Assert.IsType<ToggleRowViewModel>(page.Options[0]).Value = false;
        Assert.IsType<ToggleRowViewModel>(page.Options[0]).Value = true;
        Assert.Equal("half past three", time.Text);

        time.Text = "04:30";
        time.CommitCommand.Execute(null);

        Assert.Equal("04:30", _scanner.Time);
        Assert.Null(time.Error);
        Assert.True(time.IsChanged);
    }

    [Fact]
    public void TheFold_SaysWhatWasChangedInIt_AndSetsItBack()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var scan = Assert.IsType<ToggleRowViewModel>(page.Options[0]);
        var fixable = Assert.IsType<ToggleRowViewModel>(page.AdvancedOptions[2]);
        var time = Assert.IsType<TextRowViewModel>(page.AdvancedOptions[1]);

        fixable.Value = true;
        time.Text = "04:30";
        time.CommitCommand.Execute(null);
        _scanner.Refresh = "fast";

        Assert.Equal("2 changed", page.Advanced.ChangedText);
        Assert.True(fixable.IsChanged);

        // What is in view at once is not marked, and not what is set back.
        Assert.False(page.Options[1].IsChanged);
        Assert.True(page.Options[1].DiffersFromDefault);
        Assert.False(scan.IsChanged);

        page.Advanced.ResetCommand.Execute(null);

        Assert.Equal((false, "03:00", "fast"), (_scanner.OnlyFixable, _scanner.Time, _scanner.Refresh));
        Assert.Equal("03:00", time.Text);
        Assert.False(fixable.Value);
        Assert.Null(page.Advanced.ChangedText);
    }

    [Fact]
    public void Page_FollowsWhatTheWidgetChangedByItself()
    {
        var page = new WidgetOptionsViewModel(_scanner);
        var fixable = Assert.IsType<ToggleRowViewModel>(page.AdvancedOptions[2]);
        var time = Assert.IsType<TextRowViewModel>(page.AdvancedOptions[1]);

        _scanner.OnlyFixable = true;
        _scanner.Time = "06:00";
        _scanner.Tell();

        Assert.True(fixable.Value);
        Assert.Equal("06:00", time.Text);
        Assert.Equal("2 changed", page.Advanced.ChangedText);
    }

    [Fact]
    public void AnAccount_IsStoredByItsId_AndIsNoValueThatIsSetBack()
    {
        var accounts = new AccountRegistry(new InMemoryWidgetSettingsStore(), new InMemorySecretStore());
        var gitLab = accounts.Add("GitLab", "glpat-1").Account!;
        var signedIn = new SignedIn();
        var page = new WidgetOptionsViewModel(signedIn, accounts);
        var row = Assert.IsType<AccountRowViewModel>(Assert.Single(page.AdvancedOptions));
        Assert.Same(accounts, row.Accounts);
        Assert.Null(row.AccountId);

        row.AccountId = gitLab.Id;

        Assert.Equal(gitLab.Id, signedIn.AccountId);
        Assert.Equal(1, signedIn.Stored);

        // Setting it to what it is asks nothing of the widget.
        row.AccountId = gitLab.Id;
        Assert.Equal(1, signedIn.Stored);

        // Which account is used counts as no change, and setting the rest back keeps the access.
        Assert.False(row.IsChanged);
        Assert.Null(page.Advanced.ChangedText);
        page.Advanced.ResetCommand.Execute(null);
        Assert.Equal(gitLab.Id, signedIn.AccountId);

        // The field lets go of an account that was removed, which the widget stores as none.
        row.AccountId = null;
        Assert.Null(signedIn.AccountId);
    }

    [Fact]
    public async Task AnAction_SaysWhatItCameTo_UntilSomethingOnThePageChanges()
    {
        var accounts = new AccountRegistry(new InMemoryWidgetSettingsStore(), new InMemorySecretStore());
        var connected = new Connected();
        var page = new WidgetOptionsViewModel(connected, accounts);
        var test = Assert.IsType<ActionRowViewModel>(page.Options[0]);
        Assert.Equal(("Connection", "Test connection"), (test.Title, test.Label));
        Assert.True(test.IsButton);
        Assert.False(test.IsLink);
        Assert.False(test.HasResult);

        // While it runs the button is busy, and a second press starts nothing.
        test.RunCommand.Execute(null);
        Assert.True(test.IsRunning);
        Assert.False(test.CanRun);
        test.RunCommand.Execute(null);
        connected.Answer.SetResult(WidgetActionResult.Success("Connected as dana"));
        await test.Running;
        Assert.Equal(1, connected.Runs);
        Assert.False(test.IsRunning);
        Assert.Equal((true, "Connected as dana", true, false), (test.HasResult, test.ResultText, test.IsGood, test.IsBad));

        // It may no longer hold once an option changed, or the account it signed in with.
        Assert.IsType<ToggleRowViewModel>(page.Options[2]).Value = true;
        Assert.False(test.HasResult);

        connected.Answer = new TaskCompletionSource<WidgetActionResult>();
        test.RunCommand.Execute(null);
        connected.Answer.SetResult(WidgetActionResult.Failure("401 · The token was rejected."));
        await test.Running;
        Assert.Equal((true, "401 · The token was rejected.", false, true), (test.HasResult, test.ResultText, test.IsGood, test.IsBad));
        accounts.Add("GitLab", "glpat-1");
        Assert.False(test.HasResult);

        // What the widget throws is told as what went wrong; an action that is simply done says nothing.
        connected.Answer = new TaskCompletionSource<WidgetActionResult>();
        test.RunCommand.Execute(null);
        connected.Answer.SetException(new InvalidOperationException("No server is set."));
        await test.Running;
        Assert.Equal(("No server is set.", true), (test.ResultText, test.IsBad));

        connected.Answer = new TaskCompletionSource<WidgetActionResult>();
        test.RunCommand.Execute(null);
        connected.Answer.SetResult(WidgetActionResult.Done);
        await test.Running;
        Assert.False(test.HasResult);

        // An action sets nothing: it counts as no change, and setting the rest back passes it by.
        Assert.False(test.DiffersFromDefault);
    }

    [Fact]
    public async Task AnActionThatStillRuns_IsCancelledWhenTheSettingsClose()
    {
        var connected = new Connected { WaitsForCancel = true };
        var page = new WidgetOptionsViewModel(connected);
        var test = Assert.IsType<ActionRowViewModel>(page.Options[0]);

        test.RunCommand.Execute(null);
        page.Close();
        await test.Running;

        Assert.True(connected.WasCancelled);
        Assert.False(test.IsRunning);
        Assert.False(test.HasResult);
    }

    [Fact]
    public void AnActionWithAnAddress_IsALinkThatOpensIt()
    {
        var opened = new List<Uri>();
        var page = new WidgetOptionsViewModel(new Connected(), openUrl: opened.Add);
        var link = Assert.IsType<ActionRowViewModel>(page.Options[1]);
        Assert.True(link.IsLink);
        Assert.False(link.IsButton);
        Assert.Equal("Create a token on github.com ↗", link.LinkLabel);

        link.OpenCommand.Execute(null);

        Assert.Equal([new Uri("https://github.com/settings/tokens/new?scopes=repo")], opened);
        Assert.False(link.HasResult);
    }

    [Fact]
    public void AnAction_IsEitherAButtonOrALink()
    {
        var neither = Assert.Throws<NotSupportedException>(() => new WidgetOptionsViewModel(new Unclear { Both = false }));
        Assert.Equal("The action 'Connection' needs either Run or Url, and not both.", neither.Message);
        Assert.Throws<NotSupportedException>(() => new WidgetOptionsViewModel(new Unclear { Both = true }));
    }

    [Fact]
    public void AList_AddsWhatIsTyped_AndSaysWhatIsWrongWithAnEntry()
    {
        var ports = new Ports();
        var page = new WidgetOptionsViewModel(ports);
        var list = Assert.IsType<ListRowViewModel>(Assert.Single(page.Options));
        Assert.Equal("Ports to watch", list.Title);
        Assert.Equal(("Port", "Name"), (list.Lead!.Placeholder, list.Main.Placeholder));
        Assert.Equal((true, false), (list.Lead.IsCode, list.Main.IsCode));
        Assert.Equal(72, list.LeadColumnWidth);
        Assert.Equal(["5432 postgres"], Lines(list));

        // What is typed is trimmed and handed over; the fields are empty for the next one.
        list.Lead.Text = " 8080 ";
        list.Main.Text = "orders-api ";
        list.AddCommand.Execute(null);
        Assert.Equal(["5432 postgres", "8080 orders-api"], Lines(list));
        Assert.Equal((string.Empty, string.Empty), (list.Lead.Text, list.Main.Text));
        Assert.False(list.HasError);

        // What the widget refuses stays in the fields, with what is wrong with it.
        list.Lead.Text = "80800";
        list.Main.Text = "orders-api";
        list.AddCommand.Execute(null);
        Assert.Equal("Port must be a number between 1 and 65535.", list.Error);
        Assert.Equal(("80800", "orders-api"), (list.Lead.Text, list.Main.Text));
        Assert.Equal(2, list.Entries.Count);

        // Corrected, it is taken and the complaint is gone.
        list.Lead.Text = "8081";
        list.AddCommand.Execute(null);
        Assert.False(list.HasError);
        Assert.Equal(["5432 postgres", "8080 orders-api", "8081 orders-api"], Lines(list));

        // Enter in empty fields is no entry.
        list.AddCommand.Execute(null);
        Assert.False(list.HasError);
        Assert.Equal(3, ports.Entries.Count);

        // What a list holds counts as no change.
        Assert.False(list.DiffersFromDefault);
    }

    [Fact]
    public void AList_RemovesAnEntryWithoutAsking_AndPutsItBack()
    {
        var ports = new Ports();
        ports.Entries.Add(("8080", "orders-api"));
        ports.Entries.Add(("6379", "redis"));
        var page = new WidgetOptionsViewModel(ports);
        var list = Assert.IsType<ListRowViewModel>(Assert.Single(page.Options));
        Assert.False(list.HasRemoved);

        list.Entries[1].RemoveCommand.Execute(null);

        Assert.Equal(["5432 postgres", "6379 redis"], Lines(list));
        Assert.Equal("Removed 8080 orders-api", list.RemovedText);

        // It comes back at the end, since the widget only knows how to add.
        list.UndoCommand.Execute(null);
        Assert.Equal(["5432 postgres", "6379 redis", "8080 orders-api"], Lines(list));
        Assert.False(list.HasRemoved);

        // Only the last one that was removed can be put back, and adding another entry settles it.
        list.Entries[0].RemoveCommand.Execute(null);
        list.Entries[0].RemoveCommand.Execute(null);
        Assert.Equal("Removed 6379 redis", list.RemovedText);
        list.Lead!.Text = "9000";
        list.Main.Text = "minio";
        list.AddCommand.Execute(null);
        Assert.False(list.HasRemoved);
        Assert.Equal(["8080 orders-api", "9000 minio"], Lines(list));
    }

    [Fact]
    public void AList_HasOneColumnOrTwo()
    {
        var hosts = new Ports { ColumnCount = 1 };
        var list = Assert.IsType<ListRowViewModel>(Assert.Single(new WidgetOptionsViewModel(hosts).Options));
        Assert.False(list.HasLead);
        Assert.Null(list.Lead);
        list.Main.Text = "9090";
        list.AddCommand.Execute(null);
        Assert.Equal("9090", list.Entries[^1].Main);
        Assert.Null(list.Entries[^1].Lead);

        var wide = Assert.Throws<NotSupportedException>(() => new WidgetOptionsViewModel(new Ports { ColumnCount = 3 }));
        Assert.Equal("The list 'Ports to watch' needs one column or two, and names 3.", wide.Message);
    }

    private static string[] Lines(ListRowViewModel list) => [.. list.Entries.Select(entry => string.Join(' ', entry.Texts))];

    [Fact]
    public void AWidgetThatNamesNothing_HasNoPage()
    {
        Assert.False(new WidgetOptionsViewModel(new Nothing()).HasContent);
    }

    /// <summary>What a widget that scans images would let the user set.</summary>
    private sealed class Scanner : IWidgetSettings
    {
        public event EventHandler? Changed;

        public bool Scan { get; set; } = true;

        public string Refresh { get; set; } = "normal";

        public string Threshold { get; set; } = "high";

        public string Time { get; set; } = "03:00";

        public bool OnlyFixable { get; set; }

        /// <summary>How often the widget was asked to store something.</summary>
        public int Stored { get; private set; }

        public string Description => "Which images are scanned.";

        public string? OptionsTitle { get; init; } = "Scan";

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetToggleOption
            {
                Title = "Scan images",
                Hint = "Looks for known vulnerabilities.",
                Default = true,
                Get = () => Scan,
                Set = value => Store(() => Scan = value),
            },
            new WidgetChoiceOption
            {
                Title = "Refresh",
                Choices = [new("fast", "Fast"), new("normal", "Normal"), new("economical", "Economical")],
                Default = "normal",
                Get = () => Refresh,
                Set = value => Store(() => Refresh = value),
            },
            new WidgetChoiceOption
            {
                Title = "Warn from",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Choices = [new("low", "Low"), new("medium", "Medium"), new("high", "High"), new("critical", "Critical")],
                Default = "high",
                Get = () => Threshold,
                Set = value => Store(() => Threshold = value),
            },
            new WidgetTextOption
            {
                Title = "Scan at",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Placeholder = "hh:mm",
                IsCode = true,
                Default = "03:00",
                Get = () => Time,
                Set = value =>
                {
                    if (!TimeOnly.TryParseExact(value, "HH:mm", out _))
                    {
                        return "Enter the time as hh:mm.";
                    }

                    Store(() => Time = value);
                    return null;
                },
            },
            new WidgetToggleOption
            {
                Title = "Only fixable",
                IsAdvanced = true,
                IsAvailable = () => Scan,
                Get = () => OnlyFixable,
                Set = value => Store(() => OnlyFixable = value),
            },
        ];

        public void Tell() => Changed?.Invoke(this, EventArgs.Empty);

        private void Store(Action store)
        {
            store();
            Stored++;
        }
    }

    /// <summary>What a widget that needs an access token would let the user set.</summary>
    private sealed class SignedIn : IWidgetSettings
    {
        public string? AccountId { get; private set; }

        public int Stored { get; private set; }

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetAccountOption
            {
                Title = "Account",
                Hint = "The access token the deployments are read with.",
                IsAdvanced = true,
                Get = () => AccountId,
                Set = id =>
                {
                    AccountId = id;
                    Stored++;
                },
            },
        ];
    }

    /// <summary>What a widget that signs in somewhere would offer to press.</summary>
    private sealed class Connected : IWidgetSettings
    {
        public TaskCompletionSource<WidgetActionResult> Answer { get; set; } = new();

        public int Runs { get; private set; }

        public bool WaitsForCancel { get; init; }

        public bool WasCancelled { get; private set; }

        public bool Verbose { get; private set; }

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetActionOption
            {
                Title = "Connection",
                Hint = "Signs in with the chosen account and reads one repository.",
                Label = "Test connection",
                Run = RunAsync,
            },
            new WidgetActionOption
            {
                Title = "Token",
                Hint = "Needs the scope repo.",
                Label = "Create a token on github.com",
                Url = new Uri("https://github.com/settings/tokens/new?scopes=repo"),
            },
            new WidgetToggleOption { Title = "Verbose", Get = () => Verbose, Set = value => Verbose = value },
        ];

        private async Task<WidgetActionResult> RunAsync(CancellationToken cancellationToken)
        {
            Runs++;
            if (!WaitsForCancel)
            {
                return await Answer.Task;
            }

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                WasCancelled = true;
                throw;
            }

            return WidgetActionResult.Done;
        }
    }

    /// <summary>An action that does not say what it is.</summary>
    private sealed class Unclear : IWidgetSettings
    {
        public bool Both { get; init; }

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetActionOption
            {
                Title = "Connection",
                Label = "Test connection",
                Run = Both ? _ => Task.FromResult(WidgetActionResult.Done) : null,
                Url = Both ? new Uri("https://example.com") : null,
            },
        ];
    }

    /// <summary>What a widget that watches ports would let the user edit.</summary>
    private sealed class Ports : IWidgetSettings
    {
        public int ColumnCount { get; init; } = 2;

        public List<(string Port, string Name)> Entries { get; } = [("5432", "postgres")];

        public IReadOnlyList<WidgetOption> Options =>
        [
            new WidgetListOption
            {
                Title = "Ports to watch",
                Hint = "A dot turns red when nothing answers on the port.",
                Columns =
                [
                    .. new[]
                    {
                        new WidgetListColumn("Port") { IsCode = true, IsShort = true },
                        new WidgetListColumn("Name"),
                        new WidgetListColumn("Owner"),
                    }.Take(ColumnCount),
                ],
                Get = () => [.. Entries.Select(entry => (IReadOnlyList<string>)(ColumnCount == 1 ? [entry.Port] : [entry.Port, entry.Name]))],
                Add = texts =>
                {
                    if (!int.TryParse(texts[0], out var port) || port is < 1 or > 65535)
                    {
                        return "Port must be a number between 1 and 65535.";
                    }

                    Entries.Add((texts[0], texts.Count > 1 ? texts[1] : string.Empty));
                    return null;
                },
                Remove = Entries.RemoveAt,
            },
        ];
    }

    private sealed class Nothing : IWidgetSettings;
}
