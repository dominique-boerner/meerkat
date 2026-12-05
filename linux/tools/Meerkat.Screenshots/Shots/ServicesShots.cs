using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.Widgets.Services.Checks;
using Meerkat.Widgets.Services.Settings;
using Meerkat.Widgets.Services.ViewModels;
using Meerkat.Widgets.Services.Views;

namespace Meerkat.Screenshots.Shots;

/// <summary>The Services widget: its page with the heading above it, and its settings, on made-up services.</summary>
internal sealed class ServicesShots : IShots
{
    // The content of the panel at its default and its smallest width, and of the settings window.
    private const double PanelWidth = 592;
    private const double NarrowPanelWidth = 432;
    private const double SettingsWidth = 640;

    public IEnumerable<Shot> Shots() =>
    [
        Widget("services-widget", PanelWidth, demo => demo.Disturbed()),
        Widget("services-widget-narrow", NarrowPanelWidth, demo => demo.Disturbed()),
        Widget("services-widget-empty", PanelWidth, demo =>
        {
            demo.ViewModel.Start();
            return Task.CompletedTask;
        }),
        Settings("services-settings", 2, _ => Task.CompletedTask),
        Settings("services-settings-empty", 0, _ => Task.CompletedTask),
        Settings("services-settings-form", 2, async model =>
        {
            model.EditEndpointCommand.Execute(model.Endpoints[1]);
            await model.TestCommand.ExecuteAsync(null);
        }),
        Settings("services-settings-form-custom", 2, async model =>
        {
            model.AddEndpointCommand.Execute(null);
            model.Name = "Build farm";
            model.Url = "https://ci.example.com/health";
            model.IsCustomJson = true;
            model.StatePath = "checks[0].state";
            model.OkValues = "ok, passing";
            model.WarningValues = "degraded";
            await model.TestCommand.ExecuteAsync(null);
        }),
        Settings("services-settings-form-error", 4, model =>
        {
            model.AddEndpointCommand.Execute(null);
            model.IsHttpStatus = true;
            model.Url = "intranet";
            model.SaveCommand.Execute(null);
            return Task.CompletedTask;
        }),
        Settings("services-settings-interval", 1, model =>
        {
            model.AddEndpointCommand.Execute(null);
            return Task.CompletedTask;
        }, window => window.GetVisualDescendants().OfType<ComboBox>().Single().IsDropDownOpen = true),
    ];

    private static Shot Widget(string name, double width, Func<ServicesDemo, Task> arrange)
    {
        var demo = new Lazy<ServicesDemo>(() => new ServicesDemo());
        return new Shot(name, () => new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10,
            Children =
            {
                new ServicesHeaderView { DataContext = demo.Value.ViewModel },
                new ServicesWidgetView { DataContext = demo.Value.ViewModel },
            },
        })
        {
            Width = width,
            Prepare = _ => arrange(demo.Value),
        };
    }

    private static Shot Settings(string name, int endpoints, Func<ServicesSettingsPageViewModel, Task> arrange, Action<Window>? interact = null)
    {
        var model = new Lazy<ServicesSettingsPageViewModel>(() => ServicesDemo.SettingsPage(endpoints));
        return new Shot(name, () => new ServicesSettingsView { DataContext = model.Value })
        {
            Width = SettingsWidth,
            Height = interact is null ? null : 520,
            Prepare = async window =>
            {
                await arrange(model.Value);
                Dispatcher.UIThread.RunJobs();
                interact?.Invoke(window);
            },
        };
    }

    private sealed class ServicesDemo
    {
        private readonly DemoChecker _checker = new();
        private readonly DemoClock _clock = new();
        private readonly DemoStore _store = new();
        private ServicesWidgetViewModel? _viewModel;

        // Built on first use, so that the services of a scene are entered before the widget loads them.
        public ServicesWidgetViewModel ViewModel => _viewModel ??= new ServicesWidgetViewModel(
            _checker, new ServicesSettingsSource(_store), new DemoOverlay(), new DemoOverlay(), _clock);

        public static ServicesSettingsPageViewModel SettingsPage(int endpoints)
        {
            ServiceEndpoint[] all =
            [
                Endpoint("GitHub", "https://www.githubstatus.com"),
                Endpoint("Package registry", "https://status.registry.example.com/with/a/rather/long/path/that/is/cut"),
                Endpoint("npm", "https://status.npmjs.org"),
                Endpoint("Docker Hub", "https://www.dockerstatus.com"),
            ];
            return new ServicesSettingsPageViewModel(new ServicesWidgetSettings { Endpoints = [.. all.Take(endpoints)] }, new DemoChecker());
        }

        /// <summary>An outage, a disturbance, a muted one and services that are fine or could not be asked.</summary>
        public async Task Disturbed()
        {
            _store.Save("services", new ServicesWidgetSettings
            {
                Endpoints =
                [
                    Endpoint("GitHub", "https://www.githubstatus.com"),
                    Endpoint("Docker Hub", "https://www.dockerstatus.com"),
                    Endpoint("Package registry", "https://status.registry.example.com"),
                    Endpoint("Chat", "https://status.chat.example.com", isMuted: true),
                    Endpoint("npm", "https://status.npmjs.org"),
                    Endpoint("Internal wiki", "https://wiki.example.internal"),
                    Endpoint("Brand new service", "https://status.new.example.com"),
                ],
            });
            ViewModel.Start();
            var start = _clock.GetUtcNow();

            _checker.States["GitHub"] = new ServiceState(WidgetSeverity.Ok, "All Systems Operational");
            _checker.States["npm"] = new ServiceState(WidgetSeverity.Ok, "All Systems Operational");
            _checker.States["Internal wiki"] = new ServiceState(WidgetSeverity.Ok, "Reachable");
            _checker.States["Docker Hub"] = new ServiceState(
                WidgetSeverity.Warning,
                "Partial System Outage",
                "Increased error rate when pulling images",
                "We have identified the cause of the elevated error rate. A fix is being rolled out region by region; "
                    + "pulls may still fail intermittently and a retry usually succeeds. Pushes are not affected. We will post another "
                    + "update once the rollout has finished and the error rate is back to normal for every region we serve. "
                    + "Until then we recommend to retry failed pulls with a delay of a few seconds, or to use a local mirror where "
                    + "one is available. Customers with a support contract can reach us through the usual channels at any time.",
                start.AddMinutes(-6),
                start.AddMinutes(-18),
                [
                    new("Registry", WidgetSeverity.Warning), new("Web", WidgetSeverity.Ok), new("Authentication", WidgetSeverity.Ok),
                    new("Automated builds", WidgetSeverity.Warning), new("Documentation", WidgetSeverity.Ok), new("Billing", WidgetSeverity.Ok),
                    new("Not shown", WidgetSeverity.Ok),
                ]);
            _checker.States["Package registry"] = new ServiceState(WidgetSeverity.Error, "Major Outage", Since: start.AddHours(-2));
            _checker.States["Chat"] = new ServiceState(WidgetSeverity.Warning, "Minor Service Outage", "Messages arrive late", Since: start.AddMinutes(-47));

            foreach (var service in ViewModel.Services.Where(service => service.Name != "Brand new service").ToList())
            {
                await ViewModel.CheckAsync(service, CancellationToken.None);
            }

            _clock.Advance(TimeSpan.FromMinutes(4));
            _checker.Failures["Package registry"] = "No answer in time: the request was cancelled after 15 seconds.";
            _checker.Failures["Internal wiki"] = "Not reachable: Name or service not known (wiki.example.internal:443)";
            _checker.Failures["Brand new service"] = "The endpoint answered with HTTP 503.";
            foreach (var name in new[] { "Package registry", "Internal wiki", "Brand new service", "GitHub" })
            {
                await ViewModel.CheckAsync(ViewModel.Services.Single(service => service.Name == name), CancellationToken.None);
            }

            foreach (var service in ViewModel.Services)
            {
                service.UpdateTimes(_clock.GetUtcNow());
            }
        }

        private static ServiceEndpoint Endpoint(string name, string url, bool isMuted = false) =>
            new() { Id = name, Name = name, Url = url, IsMuted = isMuted };
    }

    private sealed class DemoChecker : IServiceChecker
    {
        public Dictionary<string, ServiceState> States { get; } = [];

        public Dictionary<string, string> Failures { get; } = [];

        public Task<ServiceCheck> CheckAsync(ServiceEndpoint endpoint, CancellationToken cancellationToken)
        {
            if (Failures.TryGetValue(endpoint.Name, out var failure))
            {
                return Task.FromException<ServiceCheck>(new ServiceCheckException(failure));
            }

            if (States.TryGetValue(endpoint.Name, out var state))
            {
                return Task.FromResult(new ServiceCheck(state, 200, TimeSpan.FromMilliseconds(184), string.Empty));
            }

            // What the test request of the settings shows.
            return Task.FromResult(endpoint.Kind == ServiceKind.CustomJson
                ? new ServiceCheck(
                    new ServiceState(WidgetSeverity.Error, "failing"),
                    200,
                    TimeSpan.FromMilliseconds(92),
                    "{\n  \"checks\": [\n    {\n      \"state\": \"failing\",\n      \"name\": \"runners\",\n      \"detail\": \"3 of 12 runners have not reported for more than ten minutes, see the dashboard\"\n    }\n  ]\n}")
                : new ServiceCheck(
                    new ServiceState(WidgetSeverity.Warning, "Partially Degraded Service"),
                    200,
                    TimeSpan.FromMilliseconds(184),
                    "{\n  \"status\": {\n    \"indicator\": \"minor\",\n    \"description\": \"Partially Degraded Service\"\n  }\n}"));
        }
    }

    // Hidden, so that the widget never checks on its own: every state is put there by the scene.
    private sealed class DemoOverlay : IOverlayState, IOverlayCommands
    {
        public bool IsVisible => false;

        public bool IsPanelOpen => false;

        public string PanelHotkeyText => "Ctrl+Alt+M";

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void OpenSettings()
        {
        }

        public void OpenUrl(Uri url)
        {
        }
    }

    private sealed class DemoClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 27, 15, 42, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }

    private sealed class DemoStore : IWidgetSettingsStore
    {
        private readonly Dictionary<string, object> _settings = [];

        public T Load<T>(string widgetId)
            where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings[widgetId] = settings;
    }
}
