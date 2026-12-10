using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.App.Accounts;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Widgets.Git;
using Meerkat.Tests.Git;
using Meerkat.Widgets.Git.Providers;
using Meerkat.Widgets.Git.Settings;
using Meerkat.Widgets.Git.ViewModels;
using Meerkat.Widgets.Git.Views;
using static Meerkat.Views.Tests.Headless;

namespace Meerkat.Views.Tests.Git;

public sealed class GitViewTests
{
    private static readonly GitProject Project = new("1", "acme/core");

    private readonly FakeGitProviderFactory _factory = new();
    private readonly GitSettingsStore _store = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly Commands _commands = new();
    private AccountRegistry? _accounts;

    // The accounts keep their names in a store of their own and their tokens where the widget keeps its secrets.
    private AccountRegistry Accounts => _accounts ??= new AccountRegistry(new FakeStore(), _secrets);

    [Fact]
    public Task TheButtonsOfAFailedPipeline_ReachTheWidget() => Run(() =>
    {
        var (window, view, model) = ShowWidget();
        Assert.False(view.FindControl<ContentControl>("FailureHost")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("ActionErrorText")!.IsVisible);

        // The card of the failed run has no buttons of its own: what can be done with it is in its menu.
        var failed = model.Pipelines.Single(row => row.IsFailed);
        var popup = Menu(view, failed);
        Assert.DoesNotContain(view.Visible<Button>(), button => button.Content is "Open job log" or "Retry");
        window.Click(view.Visible<Button>().Single(button => button.Classes.Contains("more") && button.DataContext == failed));
        Settle();
        Assert.Equal(["Open in browser", "Open job log", "Copy link", "Retry"], Entries(popup).Select(entry => entry.Content));

        Press(Entries(popup)[1]);
        Settle();
        Assert.Equal(new Uri("https://example.com/log"), _commands.Opened.Single());

        window.Click(view.Visible<Button>().Single(button => button.Classes.Contains("more") && button.DataContext == failed));
        Settle();
        Press(Entries(popup)[^1]);
        Settle();
        Assert.Equal(["7"], _factory.Providers[GitProviderKind.GitLab].Retried);

        // A click on the row of the successful run opens it.
        window.Click(Row<PipelineRowViewModel>(view));
        Assert.Equal(new Uri("https://example.com/8"), _commands.Opened.Last());

        model.ActionError = "Retry failed: no";
        Settle();
        Assert.True(view.FindControl<TextBlock>("ActionErrorText")!.IsVisible);
    });

    [Fact]
    public Task AnActionOfAPlugin_IsInTheMenuOfAFailedRunAndItsAnswerCanBeDismissed() => Run(() =>
    {
        var errorLog = new ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-tests", "reports.log"));
        var reports = new WidgetReports(errorLog);
        var apps = new MeerkatApps(reports, errorLog);
        apps.For("Acme.Hints").Reports.Actions.Add(new Contribution<WidgetReportContext>
        {
            Id = "why",
            Label = "Why?",
            Run = (_, _) => Task.FromResult(WidgetActionResult.Success("The database was down.", "refused")),
        });
        var (window, view, model) = ShowWidget(apps.For(MeerkatApps.BuiltIn));
        var widget = new GitWidget(model, new GitSettingsPage(new GitSettingsSource(_store, _secrets), _factory));
        reports.Attach(() => [new RunningWidget(widget)]);
        reports.Refresh();
        Settle();
        var failed = model.Pipelines.Single(row => row.IsFailed);
        var popup = Menu(view, failed);
        Assert.False(popup.IsOpen);

        // The card of the failed run always shows the button of its menu.
        window.Click(view.Visible<Button>().Single(button => button.Classes.Contains("more") && button.DataContext == failed));
        Settle();

        Assert.True(popup.IsOpen);
        Assert.Equal(["Open in browser", "Open job log", "Copy link", "Retry", "Why?"], Entries(popup).Select(entry => entry.Content));
        Assert.Equal(["Acme.Hints"], Texts(popup, "groupTitle"));
        Picture(window, "menu");

        Press(Entries(popup)[^1]);
        Settle();

        Assert.False(popup.IsOpen);
        var answer = view.Visible<Border>().Single(border => border.Classes.Contains("reportResult"));
        Assert.Equal(
            ["Why? · Acme.Hints", "The database was down.", "refused"],
            answer.Visible<TextBlock>().Where(text => text.Classes.Count > 0).Select(text => text.Text));
        Picture(window, "answer");

        window.Click(Button(view, "Dismiss"));
        Assert.DoesNotContain(view.Visible<Border>(), border => border.Classes.Contains("reportResult"));
    });

    [Fact]
    public Task ARightClickOnARow_OpensItsMenu_AndEscClosesIt() => Run(() =>
    {
        var (window, view, model) = ShowWidget();
        var row = Row<PipelineRowViewModel>(view);
        var popup = Menu(view, (IGitRow)row.DataContext!);

        row.RaiseEvent(new ContextRequestedEventArgs());
        Settle();

        Assert.True(popup.IsOpen);
        Assert.Equal(["Open in browser", "Copy link"], Entries(popup).Select(entry => entry.Content));
        Assert.Empty(Texts(popup, "groupTitle"));
        Picture(window, "row");

        popup.Child!.All<Border>().First(border => border.Classes.Contains("rowMenu")).RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Settle();
        Assert.False(popup.IsOpen);

        // What the menu offers does the same as the click on the row.
        row.RaiseEvent(new ContextRequestedEventArgs());
        Settle();
        Press(Entries(popup)[0]);
        Settle();
        Assert.Equal(new Uri("https://example.com/8"), _commands.Opened.Single());
        Assert.False(popup.IsOpen);

        // The button of the row opens the menu and not the browser.
        window.Click(row.All<Button>().Single(button => button.Classes.Contains("more")));
        Settle();
        Assert.True(popup.IsOpen);
        Assert.Single(_commands.Opened);
        Press(Entries(popup)[^1]);
        Settle();
        Assert.Null(model.ActionError);
    });

    [Fact]
    public Task ARequest_HasTheMenuAndOpensOnAClickToo() => Run(() =>
    {
        var (window, view, model) = ShowWidget();
        window.Click(view.Visible<Button>().Where(button => button.Classes.Contains("tab")).ElementAt(1));
        Settle();
        var row = Row<ChangeRequestRowViewModel>(view);
        var popup = Menu(view, (IGitRow)row.DataContext!);

        window.Click(row);
        Assert.Equal(new Uri("https://example.com/mr"), _commands.Opened.Single());

        row.RaiseEvent(new ContextRequestedEventArgs());
        Settle();
        Assert.Equal(["Open in browser", "Copy link"], Entries(popup).Select(entry => entry.Content));
    });

    [Fact]
    public Task TheStages_HaveAnArrowBetweenThemButNoneBeforeTheFirst() => Run(() =>
    {
        var (_, view, _) = ShowWidget();

        var arrows = view.All<TextBlock>().Where(text => text.Classes.Contains("arrow")).Select(arrow => arrow.IsVisible);

        Assert.Equal([false, true], arrows);
    });

    [Fact]
    public Task TheTabs_SwitchTheList() => Run(() =>
    {
        var (window, view, model) = ShowWidget();
        var tabs = view.Visible<Button>().Where(button => button.Classes.Contains("tab")).ToList();

        // Without schedules there is no tab for them.
        Assert.Equal(3, tabs.Count);

        window.Click(tabs[1]);

        Assert.Equal(GitTab.ReviewRequests, model.SelectedTab);
        Assert.True(view.FindControl<ScrollViewer>("ReviewRequestList")!.IsVisible);
        Assert.False(view.FindControl<ScrollViewer>("PipelineList")!.IsVisible);
        Assert.Contains("selected", tabs[1].Classes);
        Assert.DoesNotContain("selected", tabs[0].Classes);
        Assert.Contains("attention", tabs[1].Classes);
    });

    [Fact]
    public Task AFailure_ShowsItsCardAndGreysTheDataOut() => Run(() =>
    {
        var (window, view, model) = ShowWidget();
        _factory.Providers[GitProviderKind.GitLab].Failure = new GitProviderException(GitFailureKind.Unauthorized, "No.");

        model.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
        Settle();

        Assert.True(view.FindControl<ContentControl>("FailureHost")!.IsVisible);
        Assert.Equal(0.45, view.FindControl<Grid>("Lists")!.Opacity);
        window.Click(Button(view, "Renew token"));
        Assert.Equal(new Uri("https://git.example.com/tokens"), _commands.Opened.Single());
        window.Click(Button(view, "Settings"));
        Assert.Equal(1, _commands.SettingsOpened);
    });

    [Fact]
    public Task TheChips_ChooseTheProvider() => Run(() =>
    {
        var (window, view, model) = ShowSettings(token: null);
        Assert.True(view.FindControl<RadioButton>("GitLabChoice")!.IsChecked);
        Assert.True(view.FindControl<TextBlock>("NoProjectsHint")!.IsVisible);
        Assert.False(view.FindControl<Button>("SignOutButton")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("ConnectionStatusText")!.IsVisible);

        window.Click(view.FindControl<Button>("CreateTokenButton")!);
        Assert.Equal("https://gitlab.com/-/user_settings/personal_access_tokens?name=Meerkat&scopes=api", _commands.Opened.Single().AbsoluteUri);

        window.Click(view.FindControl<RadioButton>("GitHubChoice")!);
        Assert.Equal(GitProviderKind.GitHub, model.Provider);
        Assert.Equal(GitWidgetSettings.DefaultGitHubUrl, model.ServerUrl);
        window.Click(view.FindControl<Button>("CreateTokenButton")!);
        Assert.Equal(
            "https://github.com/settings/tokens/new?description=Meerkat&scopes=repo",
            _commands.Opened.Last().AbsoluteUri);

        window.Click(view.FindControl<RadioButton>("GitLabChoice")!);
        Assert.Equal(GitProviderKind.GitLab, model.Provider);
        Assert.False(view.FindControl<RadioButton>("GitHubChoice")!.IsChecked);
    });

    [Fact]
    public Task AnAccountThatIsChosen_SignsIn() => Run(() =>
    {
        _factory.Providers[GitProviderKind.GitLab].Projects.AddRange([Project, new GitProject("2", "acme/web")]);
        var account = Accounts.Add("GitLab Acme", "secret").Account!;
        var (window, view, model) = ShowSettings(token: null);

        // No token is typed here: the field offers the accounts, and what adds one.
        Assert.DoesNotContain(view.Visible<TextBox>(), box => box.Name == "TokenBox");
        var choice = view.FindControl<AccountInput>("AccountBox")!.Visible<ComboBox>().Single();
        Assert.Equal(2, choice.ItemCount);
        Assert.Null(model.AccountId);

        choice.SelectedIndex = 0;
        Settle();

        // Choosing the account connects at once, with its token.
        Assert.Equal(account.Id, model.AccountId);
        Assert.Equal(account.Id, _store.Git.AccountId);
        Assert.Equal("secret", _factory.Tokens[^1]);
        Assert.Equal("Connected as dev", view.FindControl<TextBlock>("ConnectionStatusText")!.Text);
        window.Click(view.FindControl<Button>("TestButton")!);

        Assert.Equal("secret", Assert.Single(_secrets.Secrets).Value);
        Assert.True(view.FindControl<Button>("SignOutButton")!.IsVisible);
        Assert.True(view.FindControl<TextBlock>("ConnectionStatusText")!.IsVisible);
        Assert.False(view.FindControl<TextBlock>("NoProjectsHint")!.IsVisible);

        // What the provider has is offered once it is asked for, and narrowed by what is typed.
        Assert.False(view.FindControl<StackPanel>("AddProjectPanel")!.IsVisible);
        window.Click(view.FindControl<ToggleButton>("AddProjectButton")!);
        var projects = view.FindControl<ItemsControl>("ProjectList")!;
        Assert.Equal(2, projects.Visible<Button>().Count());
        Assert.Equal("0 of 2", view.FindControl<TextBlock>("ProjectsCount")!.Text);

        view.FindControl<TextBox>("ProjectFilterBox")!.Focus();
        window.Type("web");
        window.Click(Assert.Single(projects.Visible<Button>()));

        // Added, it is a row of its own and no longer among those to add; removed, it is offered again.
        Assert.Equal([new GitProject("2", "acme/web")], _store.Git.Projects);
        Assert.Empty(projects.Visible<Button>());
        var remove = Assert.Single(view.FindControl<ItemsControl>("SelectedList")!.Visible<Button>());
        Assert.Equal("1 of 2", view.FindControl<TextBlock>("ProjectsCount")!.Text);
        window.Click(remove);
        Assert.Empty(_store.Git.Projects);
        Assert.Single(projects.Visible<Button>());
    });

    [Fact]
    public Task TheCloudflareSection_StaysClosedUntilItIsNeeded() => Run(() =>
    {
        var (window, view, model) = ShowSettings(token: null);
        var fields = view.FindControl<StackPanel>("CloudflareFields")!;
        var secretBox = view.FindControl<TextBox>("CloudflareSecretBox")!;
        Assert.False(fields.IsVisible);

        window.Click(view.FindControl<ToggleButton>("CloudflareToggle")!);
        Assert.True(fields.IsVisible);
        view.FindControl<TextBox>("CloudflareClientIdBox")!.Focus();
        window.Type("0123.access");
        secretBox.Focus();
        window.Type("cf-secret");
        Assert.Equal("0123.access", model.CloudflareClientId);
        Assert.Equal("cf-secret", model.CloudflareSecret);
        _secrets.Write("git/gitlab/git.example.com", "secret");

        // Another server URL takes what was typed for the last one away.
        model.ServerUrl = "https://git.example.com";
        secretBox.Focus();
        Settle();
        Assert.True(string.IsNullOrEmpty(secretBox.Text));
        Assert.Empty(model.CloudflareSecret);

        window.Type("cf-secret");
        window.Click(view.FindControl<Button>("TestButton")!);

        Assert.Equal("cf-secret", _secrets.Secrets["git/cloudflare-access/git.example.com:443"]);
        Assert.True(string.IsNullOrEmpty(secretBox.Text));
        Assert.True(view.FindControl<TextBlock>("StoredCloudflareSecretPlaceholder")!.IsVisible);

        window.Click(view.FindControl<Button>("RemoveCloudflareSecretButton")!);

        Assert.DoesNotContain("git/cloudflare-access/git.example.com:443", _secrets.Secrets.Keys);
        Assert.False(view.FindControl<Button>("RemoveCloudflareSecretButton")!.IsVisible);
    });

    [Fact]
    public Task TheCloudflareSectionIsOpenForAConnectionThatUsesIt_AndAbsentForGitHubCom() => Run(() =>
    {
        _store.Git.CloudflareAccessClientId = "0123.access";
        var (window, view, _) = ShowSettings(token: null);
        Assert.True(view.FindControl<StackPanel>("CloudflareFields")!.IsVisible);

        window.Click(view.FindControl<RadioButton>("GitHubChoice")!);

        Assert.False(view.FindControl<StackPanel>("CloudflareSection")!.IsVisible);
    });

    [Fact]
    public Task AStoredServiceToken_IsShownWithoutItsSecretAndStaysAsItIs() => Run(() =>
    {
        _store.Git.ServerUrl = "https://git.example.com";
        _store.Git.CloudflareAccessClientId = "0123.access";
        _secrets.Write("git/cloudflare-access/git.example.com:443", "cf-secret");

        var (window, view, model) = ShowSettings(token: "token");

        // Signed in, the form is closed: the row says how, and "Change" opens it.
        Assert.False(view.FindControl<StackPanel>("SignInForm")!.IsVisible);
        Assert.Equal("Connected as dev", view.FindControl<TextBlock>("ConnectionStatusText")!.Text);
        window.Click(view.FindControl<Button>("ChangeSignInButton")!);
        Assert.True(model.IsSignInOpen);

        Assert.Equal("0123.access", view.FindControl<TextBox>("CloudflareClientIdBox")!.Text);
        Assert.True(string.IsNullOrEmpty(view.FindControl<TextBox>("CloudflareSecretBox")!.Text));
        Assert.True(view.FindControl<TextBlock>("StoredCloudflareSecretPlaceholder")!.IsVisible);
        Assert.True(view.FindControl<Button>("RemoveCloudflareSecretButton")!.IsVisible);
        Assert.Equal("Sent over HTTPS to git.example.com:443 only.", view.FindControl<TextBlock>("CloudflareServerHintText")!.Text);

        // The page connected with what is stored, and leaving a field changes none of it.
        Assert.Equal("cf-secret", _factory.CloudflareAccesses[^1]!.ClientSecret);
        view.FindControl<TextBox>("CloudflareClientIdBox")!.Focus();
        view.FindControl<Button>("TestButton")!.Focus();
        Settle();
        Assert.Equal("0123.access", _store.Git.CloudflareAccessClientId);
        Assert.Equal("cf-secret", _secrets.Secrets["git/cloudflare-access/git.example.com:443"]);
    });

    private static Border Row<T>(Control view) => view.Visible<Border>().Single(border => border.Classes.Contains("row") && border.DataContext is T);

    private static Popup Menu(Control view, IGitRow row) =>
        view.All<Popup>().Single(popup => popup.Classes.Contains("rowMenu") && popup.DataContext == row);

    private static List<Button> Entries(Popup popup) =>
        [.. popup.Child!.All<Button>().Where(button => button.Classes.Contains("entry") && button.IsEffectivelyVisible)];

    private static IEnumerable<string?> Texts(Popup popup, params string[] classes) =>
        popup.Child!.All<TextBlock>().Where(text => text.IsEffectivelyVisible && classes.Any(text.Classes.Contains)).Select(text => text.Text);

    /// <summary>What a click on an entry of the menu does; the menu is no part of the window a test can click into.</summary>
    private static void Press(Button button)
    {
        Assert.True(button.IsEffectivelyVisible);
        button.Command!.Execute(button.CommandParameter);
    }

    // Set MEERKAT_PICTURES to a folder to see what the tests see.
    private static void Picture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MEERKAT_PICTURES") is { Length: > 0 } folder)
        {
            Settle(window);
            using var file = File.Create(Path.Combine(folder, $"git-{name}.png"));
            window.CaptureRenderedFrame()?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
    }

    private static Button Button(Control view, string content) => view.Visible<Button>().Single(button => Equals(button.Content, content));

    private (Window, GitWidgetView, GitWidgetViewModel) ShowWidget(IMeerkatApp? app = null)
    {
        var provider = _factory.Providers[GitProviderKind.GitLab];
        var now = DateTimeOffset.Now;
        provider.Runs.Add(new PipelineRun(Project, "7", "#7", "main", null, PipelineStatus.Failed, now, now, "https://example.com/7"));
        provider.Runs.Add(new PipelineRun(Project, "8", "#8", "dev", null, PipelineStatus.Success, now, now, "https://example.com/8"));
        provider.Stages["7"] = [new("build", PipelineStatus.Success, null), new("test", PipelineStatus.Failed, "https://example.com/log")];
        provider.ReviewRequests.Add(new ChangeRequest("acme/core", "!1", "Fix it", "Kim", now, "https://example.com/mr"));
        _secrets.Write(_store.Git.SecretKey, "token");
        var model = new GitWidgetViewModel(_factory, new GitSettingsSource(_store, _secrets), new Hidden(), _commands, TimeProvider.System, app);
        var view = new GitWidgetView { DataContext = model };
        var window = Show(view);
        model.Start();
        model.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
        Settle();
        return (window, view, model);
    }

    private (Window, GitSettingsView, GitSettingsPageViewModel) ShowSettings(string? token)
    {
        if (token is not null)
        {
            _secrets.Write(_store.Git.SecretKey, token);
        }

        var view = (GitSettingsView)new GitSettingsPage(new GitSettingsSource(_store, _secrets, Accounts), _factory, _commands).CreateSection();
        return (Show(view, 620, 900), view, (GitSettingsPageViewModel)view.DataContext!);
    }

    private sealed class Hidden : IOverlayState
    {
        public bool IsVisible => false;

        public bool IsPanelOpen => false;

        public string PanelHotkeyText => string.Empty;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class Commands : IOverlayCommands
    {
        public List<Uri> Opened { get; } = [];

        public int SettingsOpened { get; private set; }

        public void OpenSettings() => SettingsOpened++;

        public void OpenUrl(Uri url) => Opened.Add(url);
    }
}
