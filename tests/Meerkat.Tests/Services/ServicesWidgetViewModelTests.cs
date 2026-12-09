using Meerkat.Abstractions;
using Meerkat.Tests.Docker;
using Meerkat.Tests.Notes;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Settings;
using Meerkat.Widgets.Services.ViewModels;

namespace Meerkat.Tests.Services;

public class ServicesWidgetViewModelTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 15, 42, 0);

    // The clock of the tests runs in UTC; times reported by services carry their offset explicitly.
    private static readonly DateTimeOffset NowUtc = new(Now, TimeSpan.Zero);

    private readonly FakeServiceChecker _checker = new();
    private readonly InMemoryWidgetSettingsStore _settingsStore = new();
    private readonly FakeOverlayState _overlayState = new();
    private readonly FakeOverlayCommands _overlayCommands = new();
    private readonly ManualTimeProvider _time = new(Now);

    [Fact]
    public async Task WithoutServices_NothingIsReported()
    {
        var viewModel = CreateViewModel();

        viewModel.Start();

        Assert.True(viewModel.IsEmpty);
        Assert.Null(viewModel.Status);
        Assert.Empty(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Disturbance_IsReportedAsProminentWarningAndMovesToTheTop()
    {
        var viewModel = await StartAsync("GitHub", "Docker Hub", "npm");
        _checker.States["Docker Hub"] = new ServiceState(
            WidgetSeverity.Warning,
            "Partial System Outage",
            "Increased error rate when pulling images",
            "Cause found, fix is being rolled out.",
            NowUtc.AddMinutes(-6),
            NowUtc.AddMinutes(-18),
            [new ComponentState("Web", WidgetSeverity.Ok), new ComponentState("Registry", WidgetSeverity.Warning)]);

        await CheckAllAsync(viewModel);

        Assert.Equal(new WidgetStatus("Services", "2/3", WidgetSeverity.Warning), viewModel.Status);
        var alert = Assert.Single(viewModel.Alerts);
        Assert.Equal(
            new WidgetAlert(WidgetSeverity.Warning, "Docker Hub: Partial System Outage", "Registry: Increased error rate when pulling images", NowUtc.AddMinutes(-18), Prominent: true),
            alert with { Action = null });

        // The card leads to the page that says more about the disturbance.
        Assert.Equal(new WidgetAlertAction("Status page", "open-status-page", viewModel.Services[0].Endpoint.Id), alert.Action);

        Assert.Equal(["Docker Hub", "GitHub", "npm"], viewModel.Services.Select(service => service.Name));
        var service = viewModel.Services[0];
        Assert.True(service.IsProblem);
        Assert.Equal("since 18 min", service.SinceText);
        Assert.Equal("Latest update 6 min ago: Cause found, fix is being rolled out.", service.LatestUpdateText);
        Assert.Equal(["Registry", "Web"], service.Components.Select(component => component.Name));
        Assert.Equal("just now", viewModel.Services[1].CheckedText);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Resolved_ReturnsToTheConfiguredOrder()
    {
        var viewModel = await StartAsync("GitHub", "Docker Hub", "npm");
        _checker.States["npm"] = new ServiceState(WidgetSeverity.Error, "Major Outage");
        await CheckAllAsync(viewModel);
        Assert.Equal("npm", viewModel.Services[0].Name);
        Assert.Equal(WidgetSeverity.Error, viewModel.Status?.Severity);

        _checker.States.Remove("npm");
        await CheckAllAsync(viewModel);

        Assert.Equal(["GitHub", "Docker Hub", "npm"], viewModel.Services.Select(service => service.Name));
        Assert.Equal(new WidgetStatus("Services", "3/3", WidgetSeverity.Ok), viewModel.Status);
        Assert.Empty(viewModel.Alerts);
        Assert.Empty(viewModel.Services[2].SinceText);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Mute_SilencesTheStatusBarUntilTheServiceIsFineAgain()
    {
        var viewModel = await StartAsync("GitHub", "npm");
        _checker.States["npm"] = new ServiceState(WidgetSeverity.Warning, "Degraded");
        await CheckAllAsync(viewModel);
        var npm = viewModel.Services[0];

        viewModel.ToggleMuteCommand.Execute(npm);

        Assert.True(npm.IsMuted);
        Assert.Empty(viewModel.Alerts);

        // The count stays honest; only the color and the card are held back.
        Assert.Equal(new WidgetStatus("Services", "1/2", WidgetSeverity.Ok), viewModel.Status);
        Assert.True(_settingsStore.Load<ServicesWidgetSettings>("services").Endpoints.Single(endpoint => endpoint.Name == "npm").IsMuted);

        _checker.States.Remove("npm");
        await CheckAllAsync(viewModel);
        Assert.False(npm.IsMuted);
        Assert.False(_settingsStore.Load<ServicesWidgetSettings>("services").Endpoints.Single(endpoint => endpoint.Name == "npm").IsMuted);

        // The next incident is announced again.
        _checker.States["npm"] = new ServiceState(WidgetSeverity.Warning, "Degraded");
        await CheckAllAsync(viewModel);
        Assert.Single(viewModel.Alerts);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task FailedCheck_KeepsTheLastKnownStateAndSaysSo()
    {
        _checker.Failures["GitLab"] = "The endpoint answered with HTTP 404.";

        var viewModel = await StartAsync("GitHub", "GitLab");

        var gitLab = viewModel.Services.Single(service => service.Name == "GitLab");
        Assert.False(gitLab.IsKnown);
        Assert.False(gitLab.IsProblem);
        Assert.Equal("The endpoint answered with HTTP 404.", gitLab.CheckError);

        // Not knowing is not an alarm, but the service does not count as fine either.
        Assert.Equal(new WidgetStatus("Services", "1/2", WidgetSeverity.Ok), viewModel.Status);
        Assert.Empty(viewModel.Alerts);

        _checker.Failures.Clear();
        await CheckAllAsync(viewModel);
        Assert.True(gitLab.IsKnown);
        Assert.Null(gitLab.CheckError);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task ProblemWithoutStartTime_CountsFromTheFirstSighting()
    {
        var viewModel = await StartAsync("API");
        _checker.States["API"] = new ServiceState(WidgetSeverity.Error, "Answers with HTTP 503");
        await CheckAllAsync(viewModel);

        _time.Now = Now.AddMinutes(25);
        await CheckAllAsync(viewModel);

        Assert.Equal("since 25 min", viewModel.Services[0].SinceText);
        Assert.Equal(NowUtc, Assert.Single(viewModel.Alerts).Since);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task Commands_OpenTheStatusPageAndTheSettings()
    {
        var viewModel = await StartAsync("GitHub");

        viewModel.OpenPageCommand.Execute(viewModel.Services[0]);
        viewModel.OpenSettingsCommand.Execute(null);

        Assert.Equal([new Uri("https://github.example.com/")], _overlayCommands.OpenedUrls);
        Assert.Equal(1, _overlayCommands.OpenSettingsCalls);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task SettingsPage_TestsAndAddsAnEndpointWithoutSavingAnythingYet()
    {
        var settings = new ServicesWidgetSettings();
        var page = new ServicesSettingsPageViewModel(settings, _checker);
        Assert.Equal(["GitHub", "npm", "Docker Hub", "Maven Central"], page.Presets.Select(preset => preset.Name));

        page.AddEndpointCommand.Execute(null);
        Assert.True(page.IsStatusPage);
        Assert.False(page.IsHttpStatus || page.IsCustomJson);

        page.SaveCommand.Execute(null);
        Assert.Equal("Enter a name.", page.FormError);

        page.Name = "Docker Hub";
        page.Url = "https://www.dockerstatus.com";
        Assert.Contains("https://www.dockerstatus.com/api/v2/summary.json", page.RequestHint);
        _checker.States["Docker Hub"] = new ServiceState(WidgetSeverity.Warning, "Partial System Outage");
        await page.TestCommand.ExecuteAsync(null);

        Assert.True(page.HasTestResult);
        Assert.Equal("200 · 184 ms", page.TestSummary);
        Assert.Equal("Result: yellow · “Partial System Outage”", page.TestResultText);
        Assert.Equal(WidgetSeverity.Warning, page.TestSeverity);
        Assert.Empty(page.Endpoints);

        page.SaveCommand.Execute(null);
        Assert.False(page.IsFormOpen);
        Assert.Equal(["Docker Hub"], page.ToSettings().Endpoints.Select(endpoint => endpoint.Name));
        Assert.Empty(settings.Endpoints);

        // A service that is on the list is no longer offered as a preset.
        Assert.Equal(["GitHub", "npm", "Maven Central"], page.Presets.Select(preset => preset.Name));
        page.AddPresetCommand.Execute(page.Presets[0]);
        Assert.Equal(["Docker Hub", "GitHub"], page.Endpoints.Select(endpoint => endpoint.Name));
    }

    [Fact]
    public void SettingsPage_SaysForEachKindWhatWillBeAsked()
    {
        var page = new ServicesSettingsPageViewModel(new ServicesWidgetSettings(), _checker);
        page.AddEndpointCommand.Execute(null);
        Assert.Equal("Add a service", page.FormTitle);
        Assert.Equal("Base address of the status page", page.UrlLabel);

        // Before an address is entered there is nothing to quote.
        Assert.StartsWith("Requests the address.", page.RequestHint);

        page.Url = "https://intranet.example.com/health";
        page.IsHttpStatus = true;
        Assert.Equal("Address", page.UrlLabel);
        Assert.StartsWith("Requests https://intranet.example.com/health. A success status code (2xx) means the service is fine", page.RequestHint);

        // Radio buttons report being switched off as well; that alone chooses nothing.
        page.IsHttpStatus = false;
        Assert.True(page.IsHttpStatus);

        page.IsCustomJson = true;
        Assert.Equal("Requests https://intranet.example.com/health and reads the state from the value at the path below.", page.RequestHint);
        page.IsStatusPage = true;
        Assert.True(page.IsStatusPage);
        Assert.Contains("/api/v2/summary.json", page.RequestHint);
    }

    [Fact]
    public async Task SettingsPage_ATestThatGetsNoAnswerSaysWhy()
    {
        var page = new ServicesSettingsPageViewModel(new ServicesWidgetSettings(), _checker);
        page.AddEndpointCommand.Execute(null);

        // Nothing is asked before the form holds something that can be asked.
        await page.TestCommand.ExecuteAsync(null);
        Assert.Equal("Enter a name.", page.FormError);

        page.Name = "npm";
        page.Url = "https://status.npmjs.org";
        _checker.Failures["npm"] = "The status page did not answer.";
        await page.TestCommand.ExecuteAsync(null);

        Assert.Equal("The status page did not answer.", page.FormError);
        Assert.False(page.HasTestResult);
        Assert.False(page.IsTesting);

        // Choosing another kind throws away what an earlier test found: it was about another request.
        _checker.Failures.Clear();
        await page.TestCommand.ExecuteAsync(null);
        Assert.True(page.HasTestResult);
        Assert.Equal("Result: green · “All Systems Operational”", page.TestResultText);
        page.IsHttpStatus = true;
        Assert.False(page.HasTestResult);
    }

    [Fact]
    public void SettingsPage_KeepsTheListInOrderAndClosesTheFormOfWhatWasRemoved()
    {
        var settings = new ServicesWidgetSettings
        {
            Endpoints =
            [
                new ServiceEndpoint { Name = "GitHub", Url = "https://www.githubstatus.com", IntervalSeconds = 120 },
                new ServiceEndpoint { Name = "npm", Url = "https://status.npmjs.org", IntervalSeconds = 7200 },
            ],
        };
        var page = new ServicesSettingsPageViewModel(settings, _checker);

        // An interval from the settings file that is not on offer shows as the next longer one, or the longest.
        page.EditEndpointCommand.Execute(page.Endpoints[0]);
        Assert.Equal(("Edit GitHub", 300), (page.FormTitle, page.SelectedInterval.Seconds));
        page.EditEndpointCommand.Execute(page.Endpoints[1]);
        Assert.Equal(3600, page.SelectedInterval.Seconds);

        // Edited, a service stays where it was in the list.
        page.EditEndpointCommand.Execute(page.Endpoints[0]);
        page.Name = "GitHub status";
        page.SaveCommand.Execute(null);
        Assert.Equal(["GitHub status", "npm"], page.Endpoints.Select(endpoint => endpoint.Name));

        page.EditEndpointCommand.Execute(page.Endpoints[1]);
        page.CancelFormCommand.Execute(null);
        Assert.False(page.IsFormOpen);
        Assert.Equal("npm", page.Endpoints[1].Name);

        // The form of a service that is removed has nothing left to edit; that of another one stays open.
        page.EditEndpointCommand.Execute(page.Endpoints[0]);
        page.RemoveEndpointCommand.Execute(page.Endpoints[1]);
        Assert.True(page.IsFormOpen);
        page.RemoveEndpointCommand.Execute(page.Endpoints[0]);
        Assert.False(page.IsFormOpen);
        Assert.Empty(page.ToSettings().Endpoints);
        Assert.Contains("npm", page.Presets.Select(preset => preset.Name));
    }

    [Fact]
    public void SettingsPage_EditsCustomJsonEndpointsInPlace()
    {
        var settings = new ServicesWidgetSettings
        {
            Endpoints = [new ServiceEndpoint { Name = "API", Kind = ServiceKind.CustomJson, Url = "https://api.example.com/health", StatePath = "state", OkValues = ["ok", "up"], IntervalSeconds = 900 }],
        };
        var page = new ServicesSettingsPageViewModel(settings, _checker);

        page.EditEndpointCommand.Execute(page.Endpoints[0]);
        Assert.True(page.IsCustomJson);
        Assert.Equal("ok, up", page.OkValues);
        Assert.Equal(900, page.SelectedInterval.Seconds);

        page.OkValues = string.Empty;
        page.SaveCommand.Execute(null);
        Assert.NotNull(page.FormError);

        page.OkValues = "healthy";
        page.WarningValues = "degraded; slow";
        page.SaveCommand.Execute(null);

        var saved = Assert.Single(page.ToSettings().Endpoints);
        Assert.Equal(settings.Endpoints[0].Id, saved.Id);
        Assert.Equal(["healthy"], saved.OkValues);
        Assert.Equal(["degraded", "slow"], saved.WarningValues);
    }

    private async Task<ServicesWidgetViewModel> StartAsync(params string[] names)
    {
        _settingsStore.Save("services", new ServicesWidgetSettings
        {
            Endpoints = [.. names.Select(name => new ServiceEndpoint { Name = name, Url = $"https://{name.Replace(" ", string.Empty).ToLowerInvariant()}.example.com" })],
        });
        var viewModel = CreateViewModel();
        viewModel.Start();
        await CheckAllAsync(viewModel);
        return viewModel;
    }

    [Fact]
    public async Task CheckingAllServicesOnRequest_SaysWhichOnesAreDisturbed()
    {
        var viewModel = await StartAsync("GitHub", "Docker Hub", "npm");
        var check = viewModel.Actions.Single(action => action.Id == "check-services");

        Assert.Equal(WidgetActionResult.Success("All 3 services are fine"), await check.Run(null, CancellationToken.None));

        _checker.States["Docker Hub"] = new ServiceState(
            WidgetSeverity.Warning,
            "Partial System Outage",
            "Increased error rate when pulling images",
            null,
            NowUtc.AddMinutes(-6),
            NowUtc.AddMinutes(-18),
            []);

        Assert.Equal(WidgetActionResult.Failure("1 service is disturbed", "Docker Hub"), await check.Run(null, CancellationToken.None));
    }

    [Fact]
    public async Task CheckingAllServicesOnRequest_CountsThemInWords()
    {
        var one = await StartAsync("GitHub");
        var single = await one.Actions.Single(action => action.Id == "check-services").Run(null, CancellationToken.None);
        await one.StopAsync();
        Assert.Equal(WidgetActionResult.Success("The service is fine"), single);

        var three = await StartAsync("GitHub", "Docker Hub", "npm");
        _checker.States["Docker Hub"] = new ServiceState(WidgetSeverity.Warning, "Partial System Outage");
        _checker.States["npm"] = new ServiceState(WidgetSeverity.Error, "Major Outage");
        var result = await three.Actions.Single(action => action.Id == "check-services").Run(null, CancellationToken.None);
        await three.StopAsync();

        Assert.False(result.Succeeded);
        Assert.Equal("2 services are disturbed", result.Message);
        Assert.Equal(["Docker Hub", "npm"], result.Detail!.Split(", ").Order());
    }

    [Fact]
    public async Task AServiceThatCannotBeAsked_IsNotCountedAsDisturbed()
    {
        var viewModel = await StartAsync("GitHub", "npm");
        _checker.Failures["npm"] = "The status page did not answer.";

        var result = await viewModel.Actions.Single(action => action.Id == "check-services").Run(null, CancellationToken.None);

        // An endpoint that cannot be asked says nothing about its service; the state last learned stays.
        Assert.Equal(WidgetActionResult.Success("All 2 services are fine"), result);
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task TheStatusPageOfAService_IsOpenedInTheBrowser()
    {
        _settingsStore.Save("services", new ServicesWidgetSettings
        {
            Endpoints =
            [
                new ServiceEndpoint { Name = "GitHub", Url = "https://github.example.com/api/v2/summary.json", Kind = ServiceKind.StatusPage },
                new ServiceEndpoint { Name = "Intranet", Url = "https://intranet.example.com/health", Kind = ServiceKind.HttpStatus },
            ],
        });
        var viewModel = CreateViewModel();
        viewModel.Start();
        var action = viewModel.Actions.Single(found => found.Id == ServicesWidgetViewModel.StatusPageActionId);

        // Before the first answer nothing is known, so no colour claims a state.
        var targets = Assert.Single(action.Targets!()).Targets;
        Assert.All(targets, target => Assert.Null(target.Severity));
        _checker.States["Intranet"] = new ServiceState(WidgetSeverity.Error, "Down");
        await CheckAllAsync(viewModel);
        targets = Assert.Single(action.Targets()).Targets;
        Assert.Equal(WidgetSeverity.Error, targets.Single(target => target.Title == "Intranet").Severity);
        Assert.Equal(WidgetSeverity.Ok, targets.Single(target => target.Title == "GitHub").Severity);

        // A status page is opened at its front page, not at the address the figures are read from.
        Assert.Same(WidgetActionResult.Done, await action.Run(targets.Single(target => target.Title == "GitHub"), CancellationToken.None));
        Assert.Same(WidgetActionResult.Done, await action.Run(targets.Single(target => target.Title == "Intranet"), CancellationToken.None));
        Assert.Equal(
            ["https://github.example.com/", "https://intranet.example.com/health"],
            _overlayCommands.OpenedUrls.Select(url => url.AbsoluteUri));
        await viewModel.StopAsync();
    }

    [Fact]
    public async Task AServiceThatIsNoLongerWatched_OpensNothing()
    {
        var viewModel = await StartAsync("GitHub");
        var action = viewModel.Actions.Single(found => found.Id == ServicesWidgetViewModel.StatusPageActionId);

        var gone = await action.Run(new WidgetActionTarget("removed", "npm"), CancellationToken.None);
        var withoutTarget = await action.Run(null, CancellationToken.None);

        Assert.Equal(WidgetActionResult.Failure("npm is no longer watched"), gone);
        Assert.Equal(WidgetActionResult.Failure("The service is no longer watched"), withoutTarget);
        Assert.Empty(_overlayCommands.OpenedUrls);
        await viewModel.StopAsync();
    }

    [Fact]
    public void WithoutServices_NoActionIsOffered()
    {
        Assert.Empty(CreateViewModel().Actions);
    }

    private static async Task CheckAllAsync(ServicesWidgetViewModel viewModel)
    {
        foreach (var service in viewModel.Services.ToList())
        {
            await viewModel.CheckAsync(service, CancellationToken.None);
        }
    }

    // The overlay stays hidden, so the polling loops wait and every check in a test is one the test asked for.
    private ServicesWidgetViewModel CreateViewModel() =>
        new(_checker, new ServicesSettingsSource(_settingsStore), _overlayState, _overlayCommands, _time);

    private sealed class FakeServiceChecker : IServiceChecker
    {
        public Dictionary<string, ServiceState> States { get; } = [];

        public Dictionary<string, string> Failures { get; } = [];

        public Task<ServiceCheck> CheckAsync(ServiceEndpoint endpoint, CancellationToken cancellationToken)
        {
            if (Failures.TryGetValue(endpoint.Name, out var failure))
            {
                return Task.FromException<ServiceCheck>(new ServiceCheckException(failure));
            }

            var state = States.GetValueOrDefault(endpoint.Name) ?? new ServiceState(WidgetSeverity.Ok, "All Systems Operational");
            return Task.FromResult(new ServiceCheck(state, 200, TimeSpan.FromMilliseconds(184), "{ }"));
        }
    }
}
