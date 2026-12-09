using System.IO;
using Meerkat.Abstractions;
using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Tests.Notes;

/// <summary>The settings of the Notes widget, and what the folder of the notes does when they change.</summary>
public sealed class NotesSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void WhatHappensToTheTasks_AreOptions()
    {
        var store = new InMemoryWidgetSettingsStore();
        var source = new NotesSettingsSource(store);
        var page = new NotesSettingsPage(source);
        var told = 0;
        page.Changed += (_, _) => told++;
        var options = page.Options;

        Assert.Equal(("Where your notes are stored and what happens to finished tasks.", "Tasks"), (page.Description, page.OptionsTitle));
        Assert.Equal([false, false], options.Select(option => option.IsAdvanced));

        var completed = Assert.IsType<WidgetChoiceOption>(options[0]);
        Assert.Equal("Completed tasks", completed.Title);
        Assert.Equal(["Archive", "Delete"], completed.Choices.Select(choice => choice.Title));
        Assert.Equal(("Archive", "Archive"), (completed.Get(), completed.Default));
        completed.Set("Delete");
        Assert.Equal(CompletedTaskHandling.Delete, source.Current.CompletedTasks);

        var pinned = Assert.IsType<WidgetToggleOption>(options[1]);
        Assert.False(pinned.Get());
        pinned.Set(true);
        Assert.True(source.Current.PinTasks);
        Assert.Equal(2, told);

        // What the page does not show is not lost by a change made on it.
        Assert.Null(source.Current.Directory);
    }

    [Fact]
    public void TheDefaultFolder_IsStoredAsNotSet()
    {
        var page = new NotesSettingsPageViewModel(new NotesWidgetSettings());
        var documents = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify),
            "Meerkat",
            "Notes");
        Assert.Equal(documents, page.Directory);

        // Stored as a path it would stay behind when the documents folder moves, as with OneDrive.
        Assert.Null(page.ToSettings().Directory);
        // On Windows the same folder may be written in any case.
        page.Directory = $"  {(OperatingSystem.IsWindows() ? documents.ToUpperInvariant() : documents)}  ";
        Assert.Null(page.ToSettings().Directory);
        page.Directory = "   ";
        Assert.Null(page.ToSettings().Directory);
    }

    [Fact]
    public void AFolderOfTheUsersOwn_IsStoredAsEntered()
    {
        var page = new NotesSettingsPageViewModel(new NotesWidgetSettings());

        // Each system has its own way to write the home folder.
        var entered = OperatingSystem.IsWindows() ? @"%USERPROFILE%\Notes" : "~/Notes";
        page.Directory = $"  {entered}  ";

        // The variable stays in the settings, so the same file works on another computer; it is resolved when used.
        var stored = page.ToSettings();
        Assert.Equal(entered, stored.Directory);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Notes"), stored.GetDirectory());
    }

    [Fact]
    public void WhatThePageDoesNotShow_SurvivesAChangeMadeOnIt()
    {
        var page = new NotesSettingsPageViewModel(new NotesWidgetSettings
        {
            Directory = @"D:\Notes",
            CompletedTasks = CompletedTaskHandling.Delete,
            PinTasks = true,
            LastCleanupDate = "2026-11-27",
        });
        Assert.Equal((@"D:\Notes", "Delete", true), (page.Directory, page.SelectedCompletedTasks.DisplayName, page.PinTasks));

        page.SelectedCompletedTasks = page.CompletedTaskOptions.Single(option => option.Handling == CompletedTaskHandling.Archive);
        page.PinTasks = false;

        var stored = page.ToSettings();
        Assert.Equal((@"D:\Notes", CompletedTaskHandling.Archive, false), (stored.Directory, stored.CompletedTasks, stored.PinTasks));

        // Lost, the tasks done today would be tidied up a second time.
        Assert.Equal("2026-11-27", stored.LastCleanupDate);
    }

    [Fact]
    public void AnotherFolder_IsUsedFromTheNextAccessOn()
    {
        var first = Path.Combine(_root, "First");
        var second = Path.Combine(_root, "Second");
        var settings = new InMemoryWidgetSettingsStore();
        settings.Save("notes", new NotesWidgetSettings { Directory = first });
        var source = new NotesSettingsSource(settings);
        using var store = new FileNoteStore(source);

        // Put there directly: a folder the store has looked into is watched, and would report this write as well.
        Directory.CreateDirectory(first);
        File.WriteAllText(Path.Combine(first, "Ideas.md"), "in the first folder");
        var changes = 0;
        store.Changed += (_, _) => changes++;

        source.Update(new NotesWidgetSettings { Directory = second });

        // The widget is told, so that it shows what the new folder holds: here, nothing yet.
        Assert.Equal(1, changes);
        Assert.Empty(store.List());
        Assert.Null(store.Read("Ideas"));
        Assert.Equal(Path.Combine("Second", "Ideas.md"), store.GetDisplayPath("Ideas"));

        // The notes of the old folder are left where they are.
        store.Write("Plans", "in the second folder");
        Assert.True(File.Exists(Path.Combine(first, "Ideas.md")));
        Assert.True(File.Exists(Path.Combine(second, "Plans.md")));
    }

    [Fact]
    public void ANoteThatIsNotThere_CanBeDeletedAndOpenedWithoutHarm()
    {
        var settings = new InMemoryWidgetSettingsStore();
        settings.Save("notes", new NotesWidgetSettings { Directory = Path.Combine(_root, "Notes") });
        using var store = new FileNoteStore(new NotesSettingsSource(settings));

        // Another program may have removed it in the meantime.
        store.Delete("gone");
        store.OpenInEditor("gone");

        Assert.Empty(store.List());
    }
}
