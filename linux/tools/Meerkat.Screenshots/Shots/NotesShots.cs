using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Notes;
using Meerkat.App.Diagnostics;
using Meerkat.App.Overlay;
using Meerkat.Widgets.Notes.Scratchpad;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;
using Meerkat.Widgets.Notes.ViewModels;
using Meerkat.Widgets.Notes.Views;

namespace Meerkat.Screenshots.Shots;

/// <summary>The Notes widget with made-up notes: reading, editing, folders, searching, quick capture and settings.</summary>
internal sealed class NotesShots : IShots
{
    // The panel at its default width, without the rail and the margins around a page.
    private const double PageWidth = 584;

    private static readonly DateTime Now = new(2026, 11, 27, 15, 42, 0);

    public IEnumerable<Shot> Shots() =>
    [
        Widget("notes-widget", (window, model) =>
        {
            var blocks = window.GetVisualDescendants().OfType<Grid>().Where(grid => grid.Classes.Contains("block") && grid.IsEffectivelyVisible).ToList();
            Hover(window, blocks[1]);
        }),
        Widget("notes-widget-note", (_, model) => model.Open("Release checklist")),
        Widget("notes-widget-editing", (_, model) =>
        {
            model.Open("Release checklist");
            Dispatcher.UIThread.RunJobs();
            model.BeginEdit(model.Blocks[2]);
        }),
        Widget("notes-widget-keyboard", (window, model) =>
        {
            model.Open("Release checklist");
            Dispatcher.UIThread.RunJobs();
            model.BeginEdit(model.Blocks[1]);
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        }),
        Widget("notes-widget-search", (_, model) => model.SearchText = "deploy"),
        Widget("notes-folders", (_, model) =>
        {
            model.ExpandFolder("Projects/Website relaunch");
            model.Open("Projects/Website relaunch/Open questions");
        }),
        Widget("notes-folders-menu", (window, model) =>
        {
            var row = Row(window, "Release notes 4.2");
            Hover(window, row);
            Dispatcher.UIThread.RunJobs();
            Click(window, row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("more")));
            var menu = row.ContextMenu!;
            menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Move to")).IsSubMenuOpen = true;
        }),
        Widget(
            "notes-folders-menu-plugin",
            (window, _) =>
            {
                var row = Row(window, "Release notes 4.2");
                Hover(window, row);
                Dispatcher.UIThread.RunJobs();
                Click(window, row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("more")));
            },
            app: PluginNoteEntry()),
        Widget("notes-folders-menu-folder", (window, _) =>
        {
            var row = Row(window, "Projects");
            Hover(window, row);
            Dispatcher.UIThread.RunJobs();
            Click(window, row.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("more")));
        }),
        Widget("notes-folders-rename", (_, model) => model.BeginRenameFolder("Team")),
        Widget("notes-folders-delete", (_, model) => model.RequestDeleteFolder("Projects")),
        Widget("notes-folders-drag", (window, _) =>
        {
            var note = Row(window, "Ideas");
            var folder = Row(window, "Team");
            var from = Middle(window, note);
            window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
            window.MouseMove(from + new Point(0, -20), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            window.MouseMove(Middle(window, folder), RawInputModifiers.LeftMouseButton);
        }),
        Widget("notes-widget-empty", (_, _) => { }, empty: true),
        Widget("notes-widget-error", (_, model) =>
        {
            model.Open("Ideas");
            model.Rename("scratchpad");
        }),
        Widget("notes-widget-narrow", (_, model) => model.TogglePinCommand.Execute(null), width: 424),
        Capture("notes-capture", CaptureKind.QuickNote, string.Empty, fails: false),
        Capture("notes-capture-task", CaptureKind.QuickNote, "[] Renew the certificate of the build server", fails: false),
        Capture("notes-capture-failed", CaptureKind.QuickNote, "Ask Robin about the import limits", fails: true),
        new("notes-settings", () => new NotesSettingsPage(new NotesSettingsSource(new DemoSettings())).CreateView()) { Width = 620 },
    ];

    // The app of Meerkat itself, with the entry a made-up plugin added to the menu of a note.
    private static IMeerkatApp PluginNoteEntry()
    {
        var errorLog = new ErrorLog(Path.Combine(Path.GetTempPath(), "meerkat-screenshots", "error.log"));
        var apps = new MeerkatApps(new WidgetReports(errorLog), errorLog);
        apps.For("Acme.Summaries").Notes.NoteMenu.Add(new Contribution<NoteContext>
        {
            Id = "summarize",
            Label = "Summarize",
            Run = (_, _) => Task.FromResult(WidgetActionResult.Done),
        });
        return apps.For(MeerkatApps.BuiltIn);
    }

    private static Shot Widget(string name, Action<Window, NotesWidgetViewModel> arrange, bool empty = false, double width = PageWidth, IMeerkatApp? app = null)
    {
        var model = new Lazy<NotesWidgetViewModel>(() => CreateModel(empty, app));
        return new Shot(name, () => new DockPanel
        {
            Children =
            {
                Top(new NotesHeaderView { DataContext = model.Value, Margin = new Thickness(0, 0, 0, 10) }),
                new NotesWidgetView { DataContext = model.Value },
            },
        })
        {
            Width = width,
            Height = 520,
            Prepare = window =>
            {
                Dispatcher.UIThread.RunJobs();
                arrange(window, model.Value);
                Dispatcher.UIThread.RunJobs();
                return Task.CompletedTask;
            },
        };
    }

    private static Shot Capture(string name, CaptureKind kind, string input, bool fails) =>
        new(name, () => new QuickCaptureWindow(kind, (_, _) => !fails))
        {
            Width = 620,
            Prepare = window =>
            {
                Dispatcher.UIThread.RunJobs();
                if (input.Length > 0)
                {
                    window.KeyTextInput(input);
                    Dispatcher.UIThread.RunJobs();
                }

                if (fails)
                {
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                }

                return Task.CompletedTask;
            },
        };

    private static Control Top(Control control)
    {
        DockPanel.SetDock(control, Dock.Top);
        return control;
    }

    private static void Hover(Window window, Control control) => window.MouseMove(Middle(window, control), RawInputModifiers.None);

    private static Point Middle(Window window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Click(Window window, Control control)
    {
        var middle = Middle(window, control);
        window.MouseDown(middle, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(middle, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static Grid Row(Window window, string title) => window.GetVisualDescendants().OfType<Grid>()
        .First(grid => grid.Classes.Contains("row") && grid.DataContext is NoteListItemViewModel item && item.Title == title);

    private static NotesWidgetViewModel CreateModel(bool empty, IMeerkatApp? app)
    {
        var store = new DemoStore();
        if (!empty)
        {
            store.Add("scratchpad", Now.AddMinutes(-3), """
                ## Tasks

                - [ ] Review the **order import** merge request
                - [x] Update `appsettings.json` on staging
                - [ ] Write the release notes for *4.2*

                ## Quick notes

                ### 2026-11-27

                - 14:05 Kim: the dashboard needs the deadlines by Friday
                - 09:12 Check why `docker compose pull` is so slow

                ### 2026-11-26

                - 17:30 Deploy only after the nightly backup
                """);
            store.Add("Release checklist", Now.AddDays(-1), """
                # Release 4.2

                Before tagging, make sure the **main** branch is green and the changelog is complete.

                - Bump the version
                - Run the migration against a copy of the data
                - Tell *support* about the new import limits

                ```
                git tag -s v4.2.0
                git push origin v4.2.0
                ```

                ## Afterwards

                - [ ] Watch the error rate for an hour
                - [x] Announce the deploy
                """);
            store.Add("Ideas", Now.AddDays(-9), "A status page for the nightly jobs.\n");
            store.Add("Projects/Release notes 4.2", Now.AddDays(-2), "- Import limits\n- Faster search\n");
            store.Add("Projects/Website relaunch/Open questions", Now.AddDays(-5), "# Open questions\n\nWho writes the texts, and who do we deploy with?\n");
            store.Add("Team/Onboarding", Now.AddDays(-30), "Show how we deploy.\n");
            store.Add("Meeting with the platform team about the new cluster", Now.AddDays(-400), "We deploy on Tuesdays and never on a Friday afternoon, as agreed.\n");
        }

        var model = new NotesWidgetViewModel(store, new NotesSettingsSource(new DemoSettings()), new Clock(), commands: null, app);
        model.Start();
        return model;
    }

    private sealed class Clock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
    }

    private sealed class DemoSettings : IWidgetSettingsStore
    {
        public T Load<T>(string widgetId)
            where T : class, new() =>
            (T)(object)new NotesWidgetSettings { Directory = "/home/dev/Documents/Meerkat/Notes", LastCleanupDate = "2026-11-27", ExpandedFolders = ["Projects"] };

        public void Save<T>(string widgetId, T settings)
            where T : class
        {
        }
    }

    private sealed class DemoStore : INoteStore
    {
        private readonly Dictionary<string, (string Text, DateTime Modified)> _notes = new(StringComparer.OrdinalIgnoreCase);

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void Add(string name, DateTime modified, string text) => _notes[name] = (text.Replace("\r\n", "\n") + "\n", modified);

        public IReadOnlyList<NoteInfo> List() => [.. _notes.Select(note => new NoteInfo(note.Key, note.Value.Modified))];

        // The folders are those the notes are in; the pictures need no empty ones.
        public IReadOnlyList<string> ListFolders()
        {
            var folders = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var name in _notes.Keys)
            {
                for (var folder = NotePath.Folder(name); folder.Length > 0; folder = NotePath.Folder(folder))
                {
                    folders.Add(folder);
                }
            }

            return [.. folders];
        }

        public string? Read(string name) => _notes.TryGetValue(name, out var note) ? note.Text : null;

        public void Write(string name, string text) => _notes[name] = (text, Now);

        public bool Rename(string name, string newName) => false;

        public bool CreateFolder(string path) => false;

        public bool RenameFolder(string path, string newPath) => false;

        public void DeleteFolder(string path)
        {
        }

        public void Delete(string name) => _notes.Remove(name);

        public string GetDisplayPath(string name) => $"Notes/{name}.md";

        public string GetFilePath(string name) => $"/home/dev/Documents/Meerkat/Notes/{name}.md";

        public void OpenInEditor(string name)
        {
        }

        public void OpenFolder(string path)
        {
        }
    }
}
