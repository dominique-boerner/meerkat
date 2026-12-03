using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.App.Actions;
using Meerkat.App.Edge;
using Meerkat.App.Overlay;
using Meerkat.App.Settings;
using Meerkat.App.SettingsUi;
using Meerkat.App.Startup;
using Meerkat.App.Updates;
using Meerkat.Ssh;
using Meerkat.Widgets.Git.ViewModels;

namespace Meerkat.Screenshots.Shots;

/// <summary>The windows of the shell: status bar, panel, action search and settings.</summary>
internal sealed class ShellShots : IShots
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Now;

    public IEnumerable<Shot> Shots() =>
    [
        new("shell-statusbar", () => StatusBar()) { Width = 440 },
        new("shell-statusbar-menu", () => StatusBar())
        {
            Width = 440,
            Height = 460,
            Prepare = window =>
            {
                var card = window.GetVisualDescendants().OfType<Grid>().First(grid => grid.Classes.Contains("card"));
                var viewModel = (StatusBarViewModel)window.DataContext!;
                ((StatusBarWindow)window).OpenMenu(card, viewModel.Alerts[0]);
                return Task.CompletedTask;
            },
        },
        new("shell-panel", () => Panel(failed: false)) { Width = 680, Height = 520 },
        new("shell-panel-failure", () => Panel(failed: true)) { Width = 680, Height = 420 },
        Palette("shell-palette", _ => Task.CompletedTask),
        Palette("shell-palette-query", model =>
        {
            model.Query = "rest";
            return Task.CompletedTask;
        }),
        Palette("shell-palette-targets", model => model.AcceptAsync()),
        Palette("shell-palette-confirmation", async model =>
        {
            await model.AcceptAsync();
            await model.AcceptAsync();
        }),
        Palette("shell-palette-failure", async model =>
        {
            await model.AcceptAsync();
            await model.AcceptAsync();
            await model.AcceptAsync();
        }),
        Settings("shell-settings-general", _ => { }),
        Settings("shell-settings-edge-button", model => model.UsesEdgeButton = true),
        new("shell-edge-button", () => EdgeButtons(EdgeAttention.None)) { Width = 120, Height = 90, Margin = 0 },
        new("shell-edge-button-attention", () => EdgeButtons(
            new EdgeAttention(WidgetSeverity.Error),
            new EdgeAttention(WidgetSeverity.Warning),
            new EdgeAttention(WidgetSeverity.Error, IsKnown: true)))
        {
            Width = 250,
            Height = 90,
            Margin = 0,
        },
        Settings("shell-settings-widget", model => model.SelectWidget("notes")),
        Settings("shell-settings-sharing", model => model.SelectWidget("git")),
        Settings("shell-settings-machines", model => model.SelectMachines()),
        Settings("shell-settings-machine-form", model =>
        {
            model.SelectMachines();
            model.Machines!.AddMachineCommand.Execute(null);
            model.Machines.Name = "build server";
            model.Machines.Hostname = "build.example.org";
            model.Machines.UsesKeyFile = true;
        }),
        new("shell-startup-error", () => new Meerkat.App.Startup.StartupErrorWindow("The settings folder cannot be written to.")) { Width = 460 },
    ];

    // The button as it stands at the edge of the screen, on the grey of a desktop; side by side for several states.
    private static Border EdgeButtons(params EdgeAttention[] states)
    {
        var row = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Spacing = 32,
        };
        foreach (var attention in states)
        {
            var window = new EdgeButtonWindow();
            window.SetAttention(attention);
            var content = (Control)window.Content!;
            window.Content = null;
            content.Width = EdgeGeometry.ButtonSize;
            content.Height = EdgeGeometry.ButtonSize;
            row.Children.Add(content);
        }

        return new Border { Background = new SolidColorBrush(Color.Parse("#5A6270")), Child = row };
    }

    private static StatusBarWindow StatusBar()
    {
        var viewModel = new StatusBarViewModel();
        viewModel.Update(
            [
                new WidgetSnapshot(
                    new WidgetStatus("Docker", "3/4", WidgetSeverity.Error),
                    [
                        new WidgetAlert(WidgetSeverity.Error, "api stopped unexpectedly", "shop · exit code 137 · out of memory", Now.AddMinutes(-4))
                        {
                            Action = new WidgetAlertAction("Restart", "restart"),
                        },
                    ],
                    WidgetId: "docker",
                    Icon: "\ue7b8"),
                new WidgetSnapshot(
                    new WidgetStatus("Git", "2 PRs", WidgetSeverity.Warning),
                    [new WidgetAlert(WidgetSeverity.Warning, "Workflow run failed", "shop · main · build", Now.AddMinutes(-42), Prominent: true)],
                    WidgetId: "git",
                    Icon: "\ue943"),
                new WidgetSnapshot(new WidgetStatus("Server", "2/2", WidgetSeverity.Ok), [], WidgetId: "server"),
                new WidgetSnapshot(
                    null,
                    [],
                    new WidgetStatusCard("TODAY", [new("Review the release notes"), new("Rotate the access token", IsDone: true)]),
                    "notes"),
            ],
            Now,
            "Meta+Ctrl+M",
            notice: null);

        // A grey of a desktop behind the window, which is transparent around its content.
        return new StatusBarWindow { DataContext = viewModel, Background = new SolidColorBrush(Color.Parse("#5A6270")) };
    }

    private static PanelWindow Panel(bool failed)
    {
        var panel = new PanelViewModel();
        panel.AddWidget(new WidgetEntryViewModel("docker", "Docker", "\ue7b8")
        {
            Badge = WidgetSeverity.Error,
            Content = new TextBlock { Text = "The page of the widget." },
        });
        panel.AddWidget(new WidgetEntryViewModel("git", "Git", "\ue943") { Badge = WidgetSeverity.Warning });
        panel.AddWidget(new WidgetEntryViewModel("notes", "Notes", "\ue70b"));
        panel.SetAttentionCount(2);
        if (failed)
        {
            var command = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { });
            panel.Widgets[0].Content = null;
            panel.Widgets[0].Failure = new WidgetFailureViewModel("InvalidOperationException: The container engine did not answer.", command, command);
        }

        return new PanelWindow { DataContext = panel };
    }

    private static Shot Palette(string name, Func<ActionPaletteViewModel, Task> arrange)
    {
        ActionPaletteViewModel? viewModel = null;
        return new Shot(name, () =>
        {
            viewModel = new ActionPaletteViewModel(Actions(), []);
            return new ActionPaletteWindow(viewModel, Meerkat.App.Interop.NoWindowSystem.Instance)
            {
                Background = new SolidColorBrush(Color.Parse("#5A6270")),
            };
        })
        {
            Width = 720,
            Prepare = _ => arrange(viewModel!),
        };
    }

    private static List<PaletteAction> Actions()
    {
        WidgetAction Action(string id, string title, string? hint = null) => new()
        {
            Id = id,
            Title = title,
            Hint = hint,
            Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
        };

        return
        [
            new PaletteAction("docker", "Docker", "\ue7b8", new WidgetAction
            {
                Id = "restart",
                Title = "Restart container",
                TargetPrompt = "Which container?",
                Targets = () =>
                [
                    new WidgetActionTargetGroup("shop",
                    [
                        new WidgetActionTarget("api", "api", "stopped", WidgetSeverity.Error),
                        new WidgetActionTarget("web", "web", "running", WidgetSeverity.Ok),
                        new WidgetActionTarget("db", "db", "running", WidgetSeverity.Ok, Unavailable: "managed elsewhere"),
                    ]),
                ],
                Confirm = target => new WidgetActionConfirmation($"Restart {target!.Title}?", "Requests in flight are lost.", "Restart"),
                Run = (_, _) => Task.FromResult(new WidgetActionResult(false, "The container did not start", "port 8080 is already allocated")),
            }),
            new PaletteAction("notes", "Notes", "\ue70b", Action("quick-note", "Quick note", "Meta+Ctrl+N")),
            new PaletteAction(null, "Meerkat", "\uE713", Action("open-panel", "Open panel", "Meta+Ctrl+M")),
            new PaletteAction(null, "Meerkat", "\uE713", Action("open-settings", "Open settings")),
        ];
    }

    private static Shot Settings(string name, Action<SettingsViewModel> arrange) =>
        new(name, () =>
        {
            var folder = Directory.CreateTempSubdirectory("meerkat-shots-").FullName;
            var settings = new SettingsService(Path.Combine(folder, "settings.json"));
            var registry = new MachineRegistry(settings, new NoSecrets());
            var viewModel = new SettingsViewModel(
                settings,
                [new MonitorOption(null, "Primary monitor"), new MonitorOption("DP-1", "DP-1 – 2048 × 1152 (primary)")],
                [
                    new WidgetPageViewModel("docker", "Docker", true),
                    new WidgetPageViewModel("git", "Git", true, sharedText: GitWidgetViewModel.ReportsDescription),
                    new WidgetPageViewModel("notes", "Notes", true),
                ],
                new UpdateViewModel(),
                new MachinesPageViewModel(registry, new NoSsh(), ["build", "staging"]),
                [new WidgetHotkeyViewModel("notes/quick-note", "Quick note", "Notes", "Ctrl+Alt+N", "notes")],
                new SwitchedOff(),
                "No keys are assigned yet to: Search actions. They can be assigned in the system settings.",
                canHideFromScreenCapture: false);
            arrange(viewModel);
            var window = new SettingsWindow { DataContext = viewModel };
            window.ShowShortcuts(
                new Dictionary<string, string>
                {
                    ["toggle-panel"] = "Meta+Ctrl+M",
                    ["toggle-visibility"] = "Meta+Ctrl+H",
                    ["search-actions"] = string.Empty,
                    ["notes/quick-note"] = "Meta+Ctrl+N",
                },
                canConfigure: true);
            return window;
        })
        {
            Width = 820,
            Height = 560,
        };

    private sealed class SwitchedOff : IAutostart
    {
        public bool IsEnabled => false;

        public void SetEnabled(bool isEnabled)
        {
        }
    }

    private sealed class NoSecrets : IWidgetSecretStore
    {
        public string? Read(string key) => null;

        public void Write(string key, string secret)
        {
        }

        public void Delete(string key)
        {
        }
    }

    private sealed class NoSsh : ISshClient
    {
        public Task<SshResult> RunAsync(SshTarget target, string command, HostKeyPolicy policy, CancellationToken cancellationToken) =>
            Task.FromResult(new SshResult(0, string.Empty, string.Empty, TimeSpan.Zero));

        public IAsyncEnumerable<SshOutputLine> StreamAsync(SshTarget target, string command, HostKeyPolicy policy, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ForgetHostKeyAsync(SshTarget target, CancellationToken cancellationToken) => Task.CompletedTask;

        public void OpenTerminal(SshTarget target)
        {
        }
    }
}
