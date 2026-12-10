using System.IO;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Meerkat.Abstractions;
using Meerkat.Abstractions.Notes;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Scratchpad;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Widgets.Notes.ViewModels;

/// <summary>A row of the list on the left: a note, or a folder that notes are sorted into.</summary>
/// <param name="Name">The path of the note or of the folder, see <see cref="NotePath"/>.</param>
/// <param name="DateText">When the note was changed last; for a folder, how many notes it holds.</param>
/// <param name="IsSelected">For a folder: it is closed and the open note is somewhere in it.</param>
/// <param name="Snippet">While searching: the line of the note the text was found in; null when only the title matched.</param>
/// <param name="Depth">How many folders the row is in, which is how far it is indented.</param>
/// <param name="IsExpanded">For a folder: what is in it is listed below it.</param>
/// <param name="IsRenaming">For a folder: its name is being typed.</param>
/// <param name="Location">While searching: the folder the note is in, which the list does not show then; null at the top level.</param>
public sealed record NoteListItemViewModel(
    string Name,
    string Title,
    string DateText,
    bool IsScratchpad,
    bool IsSelected,
    string? Snippet = null,
    int Depth = 0,
    bool IsFolder = false,
    bool IsExpanded = false,
    bool IsRenaming = false,
    string? Location = null)
{
    private const double IndentPerLevel = 14;

    public bool HasSnippet => Snippet is not null;

    public bool HasLocation => Location is not null;

    public double Indent => Depth * IndentPerLevel;

    /// <summary>The scratchpad stays where it is; everything else can be sorted into folders.</summary>
    public bool CanMove => !IsScratchpad;
}

/// <summary>A folder the user asked to delete, until they confirmed that or thought better of it.</summary>
/// <param name="Text">What goes with it, such as "1 subfolder and 2 notes go to the Windows recycle bin."</param>
public sealed record FolderDeletion(string Path, string Title, string Text);

/// <summary>A place a note or a folder can be moved to.</summary>
/// <param name="Folder">The path of the folder; <see cref="NotePath.Root"/> for the top level.</param>
public sealed record NoteMoveTarget(string Folder, string Title);

/// <summary>A note whose text holds what was searched for.</summary>
/// <param name="Snippet">The first line the text was found in.</param>
public sealed record NoteSearchResult(string Name, string Title, string Snippet);

/// <summary>A note that links to the open one.</summary>
/// <param name="Name">The path of the note.</param>
/// <param name="Folder">The folders the note is in, as they are shown; empty at the top level.</param>
/// <param name="Line">The first line of the note that has the link.</param>
public sealed record Backlink(string Name, string Title, string Folder, string Line);

public sealed partial class NotesWidgetViewModel : ObservableObject, INoteWriter, INoteReader
{
    public const string ScratchpadName = "scratchpad";
    public const string ArchiveName = "archive";
    public const int MaxCardLines = 8;

    /// <summary>How wide the list of the notes is until the user drags it to another width, and the widths it can be dragged to.</summary>
    public const double DefaultListWidth = 182;
    public const double MinListWidth = 150;
    public const double MaxListWidth = 480;

    /// <summary>How much of a line a search shows around what it found.</summary>
    public const int MaxSnippetLength = 80;

    private const string ScratchpadTitle = "Scratchpad";
    private const string NewNoteName = "Untitled";
    private const string NewFolderName = "New folder";
    private const string TopLevelTitle = "Top level";
    private const string SavedText = "saved";

    // The day may change while Meerkat keeps running; this is how soon completed tasks are tidied up then.
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(10);

    private readonly INoteStore _store;
    private readonly NotesSettingsSource _settings;
    private readonly TimeProvider _time;
    private readonly IOverlayCommands? _commands;

    private SynchronizationContext? _context;
    private ITimer? _timer;
    private string _selectedName = ScratchpadName;

    // The folders whose content is listed; kept in the settings so the list looks the same after a restart.
    private readonly IMeerkatApp? _app;
    private IDisposable? _writerOffer;
    private IDisposable? _readerOffer;
    private HashSet<string> _expanded = new(NotePath.Comparer);
    private string? _renamingFolder;

    // The notes and the open one as the links were built from them last, to build them anew only when these change.
    private string _linked = string.Empty;
    private string _backlinked = string.Empty;

    // The text of the open note as last read or written; a different text on disk means someone else changed it.
    private string _knownText = string.Empty;
    private bool _isWriting;
    private WidgetStatusCard? _card;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _title = ScratchpadTitle;

    [ObservableProperty]
    private bool _isScratchpad = true;

    [ObservableProperty]
    private string _saveState = SavedText;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _pathText = string.Empty;

    [ObservableProperty]
    private bool _isPinned;

    /// <summary>The folders the open note is in, from the top level down: "Work › Clients". Empty at the top level.</summary>
    [ObservableProperty]
    private string _folderText = string.Empty;

    /// <summary>The folder that is deleted once the user confirms it; null when nothing is asked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingDeletion))]
    private FolderDeletion? _pendingDeletion;

    /// <summary>How many notes there are besides the scratchpad, for the heading of the page.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>
    /// The notes a link in the open note can lead to. It is another one whenever a note came, went or
    /// was renamed, so that the page shows anew which links lead somewhere.
    /// </summary>
    [ObservableProperty]
    private NoteLinks _links = NoteLinks.None;

    /// <summary>The notes that link to the open one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBacklinks))]
    private IReadOnlyList<Backlink> _backlinks = [];

    /// <summary>Says how many notes link to the open one.</summary>
    [ObservableProperty]
    private string _backlinksTitle = string.Empty;

    /// <param name="commands">Lets the page open the settings; without it that button does nothing.</param>
    public NotesWidgetViewModel(INoteStore store, NotesSettingsSource settings, TimeProvider time, IOverlayCommands? commands = null, IMeerkatApp? app = null)
    {
        _app = app;
        _store = store;
        _settings = settings;
        _time = time;
        _commands = commands;
    }

    public bool HasPendingDeletion => PendingDeletion is not null;

    /// <summary>
    /// Goes where a link leads: a website opens in the browser, a note opens here. A note that a link
    /// names and that is not there yet is created, next to the open one unless the link names folders,
    /// so a note can be linked before it is written.
    /// </summary>
    /// <returns>False if the link leads nowhere: no address a browser opens, or no title a note can have.</returns>
    public bool Follow(NoteLink link)
    {
        if (link.Kind == LinkKind.Web)
        {
            if (link.Address is not { } address || _commands is null)
            {
                return false;
            }

            _commands.OpenUrl(address);
            return true;
        }

        if (Links.Resolve(link.Target) is { } existing)
        {
            return Open(existing);
        }

        if (Links.Place(link.Target) is not { } name || IsReserved(name))
        {
            ShowError("This link names a note that cannot be created: its title cannot be used as a file name");
            return false;
        }

        CommitEditing();
        return Guard(() => Write(name, string.Empty)) && Open(name);
    }

    /// <summary>
    /// The notes to offer while a link is typed in the open note: those that fit what was typed, the
    /// ones changed last first, and a row that creates a note where none has this title.
    /// </summary>
    public IReadOnlyList<LinkSuggestion> SuggestLinks(string query)
    {
        IReadOnlyList<LinkSuggestion> found = [];
        Guard(() =>
        {
            var names = _store.List()
                .OrderByDescending(note => note.LastModified)
                .Select(note => note.Name)
                .Append(ScratchpadName)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            found =
            [
                .. LinkPicker.Suggest(names, _selectedName, query)
                    .Where(note => !note.IsNew || !IsReserved(note.Name))

                    // The scratchpad is offered and written with its title, as everywhere else.
                    .Select(note => note.Name == ScratchpadName ? note with { Title = ScratchpadTitle } : note),
            ];
        });
        return found;
    }

    /// <summary>
    /// What to write between the brackets for a note that was chosen while typing a link. The row
    /// that creates a note creates it, empty and without leaving the one that is being written.
    /// </summary>
    /// <returns>Null if the note could not be created.</returns>
    public string? ChooseLink(LinkSuggestion suggestion)
    {
        if (suggestion.IsNew)
        {
            if (!Guard(() => Write(suggestion.Name, string.Empty)))
            {
                return null;
            }

            Guard(RefreshList);
        }

        return suggestion.Name == ScratchpadName ? ScratchpadTitle : Links.Write(suggestion.Name);
    }

    /// <summary>How wide the list of the notes is, as the user left it.</summary>
    public double ListWidth => Math.Clamp(_settings.Current.ListWidth ?? DefaultListWidth, MinListWidth, MaxListWidth);

    public event EventHandler? StatusChanged;

    /// <summary>Raised after a note was created, so that the view lets the user name it right away.</summary>
    public event EventHandler? TitleEditRequested;

    public ObservableCollection<NoteListItemViewModel> Notes { get; } = [];

    public ObservableCollection<BlockViewModel> Blocks { get; } = [];

    /// <summary>The tasks of the scratchpad, if the user pinned them to the status bar.</summary>
    public WidgetStatusCard? StatusCard => _card;

    public void Start()
    {
        _context = SynchronizationContext.Current;
        _store.Changed += OnStoreChanged;
        _settings.Changed += OnSettingsChanged;
        _timer = _time.CreateTimer(_ => Post(Refresh), null, CleanupInterval, CleanupInterval);
        IsPinned = _settings.Current.PinTasks;
        _expanded = new HashSet<string>(_settings.Current.ExpandedFolders, NotePath.Comparer);
        Guard(LoadSelected);
        Refresh();
        OfferToWrite();
    }

    public void Stop()
    {
        _writerOffer?.Dispose();
        _writerOffer = null;
        _readerOffer?.Dispose();
        _readerOffer = null;
        CommitEditing();
        _store.Changed -= OnStoreChanged;
        _settings.Changed -= OnSettingsChanged;
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>Brings list, open note and status card in line with the files, e.g. after another program changed them.</summary>
    public void Refresh() => Guard(() =>
    {
        TidyUpCompletedTasks();
        RefreshList();
        if (_selectedName != ScratchpadName && _store.Read(_selectedName) is null)
        {
            // The open note was deleted or renamed elsewhere.
            _selectedName = ScratchpadName;
            LoadSelected();
        }
        else if (!Blocks.Any(block => block.IsEditing) && ReadSelected() is var text && text != _knownText)
        {
            Load(text);
        }

        UpdateCard();
    });

    /// <summary>The notes whose text holds the given text, the scratchpad first and then the ones changed last.</summary>
    public IReadOnlyList<NoteSearchResult> Search(string text)
    {
        var search = text.Trim();
        var results = new List<NoteSearchResult>();
        if (search.Length == 0)
        {
            return results;
        }

        Guard(() =>
        {
            foreach (var note in _store.List()
                         .Where(note => !IsName(note, ArchiveName))
                         .OrderByDescending(note => IsName(note, ScratchpadName))
                         .ThenByDescending(note => note.LastModified))
            {
                if (FindSnippet(_store.Read(note.Name), search) is { } snippet)
                {
                    results.Add(IsName(note, ScratchpadName)
                        ? new NoteSearchResult(ScratchpadName, ScratchpadTitle, snippet)
                        : new NoteSearchResult(note.Name, NotePath.Leaf(note.Name), snippet));
                }
            }
        });
        return results;
    }

    /// <summary>The scratchpad and every note of every folder, the ones changed last first, whatever the list on the page shows.</summary>
    public IReadOnlyList<NoteListItemViewModel> ListAll()
    {
        IReadOnlyList<NoteListItemViewModel> items = [];
        Guard(() => items = BuildFlatList(_store.List(), string.Empty));
        return items;
    }

    /// <summary>Shows the note with the given name, whatever the list is narrowed down to. Returns false if it is gone.</summary>
    public bool Open(string name)
    {
        CommitEditing();
        var found = false;
        Guard(() =>
        {
            var isScratchpad = string.Equals(name, ScratchpadName, StringComparison.OrdinalIgnoreCase);
            if (!isScratchpad && _store.Read(name) is null)
            {
                return;
            }

            found = true;
            _selectedName = isScratchpad ? ScratchpadName : name;
            Expand(isScratchpad ? NotePath.Root : NotePath.Folder(name));
            LoadSelected();
            RefreshList();
        });
        return found;
    }

    /// <summary>The first line of a text that holds what is searched for, cut to a length that fits a list; null if none does.</summary>
    public static string? FindSnippet(string? text, string search)
    {
        if (string.IsNullOrEmpty(text) || search.Length == 0)
        {
            return null;
        }

        foreach (var raw in text.Split('\n'))
        {
            var at = raw.IndexOf(search, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                continue;
            }

            // What Markdown puts in front of a line says nothing about what was found.
            var line = raw.Trim().TrimStart('#', '-', '*', '>', ' ');
            at = line.IndexOf(search, StringComparison.OrdinalIgnoreCase);
            if (at < 0 || line.Length <= MaxSnippetLength)
            {
                return line.Length <= MaxSnippetLength ? line : line[..MaxSnippetLength] + "…";
            }

            // Keeps what was found in view when the line is long.
            var start = Math.Clamp(at - (MaxSnippetLength / 4), 0, line.Length - MaxSnippetLength);
            return (start > 0 ? "…" : string.Empty) + line.Substring(start, MaxSnippetLength).Trim() + (start + MaxSnippetLength < line.Length ? "…" : string.Empty);
        }

        return null;
    }

    /// <summary>Saves what was typed into the capture field. Returns false if there was nothing to save or saving failed.</summary>
    public bool Capture(string input, CaptureKind kind)
    {
        return QuickCapture.Parse(input, kind) is { } capture && Save(capture);
    }

    private bool Save(QuickCapture capture)
    {
        CommitEditing();
        return Guard(() =>
        {
            var text = _store.Read(ScratchpadName) ?? ScratchpadDocument.Empty;
            var updated = capture.Kind == CaptureKind.Task
                ? ScratchpadDocument.AddTask(text, capture.Text)
                : ScratchpadDocument.AddQuickNote(text, capture.Text, _time.GetLocalNow().DateTime);
            Write(ScratchpadName, updated);
            if (IsScratchpad)
            {
                Load(updated);
            }

            AfterWrite();
        });
    }

    public void BeginEdit(BlockViewModel block)
    {
        if (block.IsEditing)
        {
            return;
        }

        CommitEditing();

        // Committing may have replaced the block, e.g. when the note was changed elsewhere in the meantime.
        if (Blocks.Contains(block))
        {
            block.EditText = block.Source.Text;
            block.IsEditing = true;
        }
    }

    /// <summary>Ends editing and saves the block if its text changed. A block left empty is removed.</summary>
    public void CommitEditing()
    {
        if (Blocks.FirstOrDefault(candidate => candidate.IsEditing) is not { } block)
        {
            return;
        }

        block.IsEditing = false;
        var text = string.Join('\n', MarkdownDocument.Normalize(block.EditText).Split('\n').Select(line => line.TrimEnd())).Trim('\n');
        if (text != block.Source.Text)
        {
            Guard(() => ApplyChange(block, text));
        }
        else if (text.Length == 0)
        {
            Blocks.Remove(block);
        }
    }

    /// <summary>
    /// Saves the block being edited and continues in a new, empty block right below it, so that writing
    /// several blocks in a row needs no mouse.
    /// </summary>
    public void CommitAndInsertBelow()
    {
        if (CommitAndLocate() is not { } position)
        {
            return;
        }

        var block = CreateBlock(new MarkdownBlock(string.Empty, 1));
        block.IsEditing = true;
        Blocks.Insert(Math.Min(position.After, Blocks.Count), block);
    }

    /// <summary>
    /// Saves the block being edited and continues editing its neighbour: the next block for a positive
    /// direction, the previous one otherwise. Past the last block a new one is started.
    /// </summary>
    public void EditAdjacent(int direction)
    {
        if (CommitAndLocate() is not { } position)
        {
            return;
        }

        var step = direction > 0 ? 1 : -1;
        var index = step > 0 ? position.After : position.Before - 1;

        // Blocks that are not shown, such as the date line of today, cannot be edited in place.
        while (index >= 0 && index < Blocks.Count && Blocks[index].IsHidden)
        {
            index += step;
        }

        if (index >= 0 && index < Blocks.Count)
        {
            BeginEdit(Blocks[index]);
        }
        else if (step > 0 && !position.WasEmpty)
        {
            AddBlock();
        }
        else if (step < 0 && position.Before < Blocks.Count)
        {
            // There is nothing above the first block; the editing simply continues where it was.
            BeginEdit(Blocks[position.Before]);
        }
    }

    /// <summary>
    /// Commits the block being edited and tells where it was: the index it started at and the index right
    /// behind what it turned into, which may be several blocks or, if it was left empty, none.
    /// </summary>
    private (int Before, int After, bool WasEmpty)? CommitAndLocate()
    {
        if (Blocks.FirstOrDefault(candidate => candidate.IsEditing) is not { } block)
        {
            return null;
        }

        var index = Blocks.IndexOf(block);
        var count = Blocks.Count;
        var wasEmpty = string.IsNullOrWhiteSpace(block.EditText);
        CommitEditing();
        return (index, Math.Clamp(index + 1 + (Blocks.Count - count), 0, Blocks.Count), wasEmpty);
    }

    /// <summary>Renames the open note. Returns false, leaving everything as it was, if the title cannot be used.</summary>
    public bool Rename(string newTitle)
    {
        var title = newTitle.Trim();
        if (IsScratchpad || title == NotePath.Leaf(_selectedName))
        {
            Title = IsScratchpad ? ScratchpadTitle : NotePath.Leaf(_selectedName);
            return true;
        }

        // A title with a separator in it would name a folder as well, and move the note there.
        var name = NotePath.Combine(NotePath.Folder(_selectedName), title);
        var isUsable = !title.Contains(NotePath.Separator) && !IsReserved(name);
        var renamed = false;
        Guard(() =>
        {
            CommitEditing();
            var before = LinkedNames();
            var was = _selectedName;
            renamed = isUsable && _store.Rename(_selectedName, name);
            if (renamed)
            {
                _selectedName = name;
                ShowLocation();
                RefreshList();
                KeepLinks(before, note => string.Equals(note, was, NotePath.Comparison) ? name : note);
            }
            else
            {
                ShowError("This title is taken or cannot be used as a file name");
            }
        });

        Title = NotePath.Leaf(_selectedName);
        return renamed;
    }

    /// <summary>Creates a note in a folder and opens it, ready to be named.</summary>
    public void NewNoteIn(string folder)
    {
        CommitEditing();
        var created = Guard(() =>
        {
            var name = FreeName(folder, NewNoteName, _store.List().Select(note => note.Name));
            Write(name, string.Empty);
            _selectedName = name;
            Expand(folder);

            // A filter would hide the new note from the list it was just added to.
            SearchText = string.Empty;
            LoadSelected();
            RefreshList();
        });

        if (created)
        {
            TitleEditRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Creates a folder in another one, or at the top level, and lets the user name it right away.</summary>
    public void NewFolderIn(string parent) => Guard(() =>
    {
        var path = FreeName(parent, NewFolderName, _store.ListFolders());
        if (!_store.CreateFolder(path))
        {
            ShowError("The folder could not be created");
            return;
        }

        Expand(parent);
        _renamingFolder = path;

        // A filter shows the notes it found without their folders, and the new one would not be seen.
        SearchText = string.Empty;
        ShowSaved();
        RefreshList();
    });

    /// <summary>Lets the user type another name for a folder, in its row of the list.</summary>
    public void BeginRenameFolder(string path)
    {
        _renamingFolder = path;
        Guard(RefreshList);
    }

    /// <summary>
    /// Ends the typing of a folder's name, which <see cref="BeginRenameFolder"/> started, and renames the
    /// folder. Without a new name everything stays as it was; returns false if the name cannot be used.
    /// </summary>
    public bool RenameFolder(string path, string? newName)
    {
        if (!string.Equals(path, _renamingFolder, NotePath.Comparison))
        {
            return true;
        }

        _renamingFolder = null;
        var name = newName?.Trim() ?? string.Empty;
        var renamed = name.Length == 0 || name == NotePath.Leaf(path);
        Guard(() =>
        {
            if (!renamed)
            {
                var newPath = NotePath.Combine(NotePath.Folder(path), name);
                CommitEditing();
                var before = LinkedNames();
                renamed = !name.Contains(NotePath.Separator) && _store.RenameFolder(path, newPath);
                if (renamed)
                {
                    FolderMoved(path, newPath);
                    ShowSaved();
                    RefreshList();
                    KeepLinks(before, note => InMovedFolder(note, path, newPath));
                    return;
                }

                ShowError("This name is taken or cannot be used for a folder");
            }

            RefreshList();
        });
        return renamed;
    }

    /// <summary>Lists what is in a folder, as a click on it would if it is closed.</summary>
    public void ExpandFolder(string path) => Guard(() =>
    {
        Expand(path);
        RefreshList();
    });

    /// <summary>
    /// The entries plugins added to the menu of a note; empty for a folder. Asked when the menu opens,
    /// so a plugin learns of the note the user pointed at, and of nothing else.
    /// </summary>
    public IReadOnlyList<NoteMenuEntry> GetMenuEntries(NoteListItemViewModel item)
    {
        if (_app is null || item.IsFolder)
        {
            return [];
        }

        var entries = new List<NoteMenuEntry>();
        Guard(() => entries.AddRange(_app.Notes.NoteMenuFor(CreateContext(item.Name))));
        return entries;
    }

    /// <summary>
    /// Runs an entry a plugin added to the menu of a note, and says next to the note how it went. What
    /// is being edited is written first, so the plugin finds in the file what the user sees.
    /// </summary>
    public async Task RunMenuEntryAsync(NoteMenuEntry entry)
    {
        CommitEditing();
        ShowMessage($"{entry.Label} …");
        var result = await entry.Run(CancellationToken.None);

        // A plugin may have changed the note, which the list and the open note should show right away.
        Refresh();
        if (!result.Succeeded)
        {
            ShowError(result.Detail is null ? result.Message ?? $"{entry.Label} failed" : $"{result.Message}: {result.Detail}");
        }
        else if (result.Message is { } message)
        {
            ShowMessage(message);
        }
        else
        {
            ShowSaved();
        }
    }

    // While the widget runs it writes the notes plugins ask for. An app that came before the contracts
    // 2.2, such as a stand-in in a test, takes no offer.
    private void OfferToWrite()
    {
        try
        {
            _writerOffer = _app?.Notes.Provide((INoteWriter)this);
        }
        catch (NotSupportedException)
        {
        }

        // Listing and searching came later, with the contracts 2.5.
        try
        {
            _readerOffer = _app?.Notes.Provide((INoteReader)this);
        }
        catch (NotSupportedException)
        {
        }
    }

    /// <summary>
    /// Names the notes for a plugin, the ones changed last first. The archive is left out, as the search
    /// leaves it out: it holds what was put away.
    /// </summary>
    IReadOnlyList<NoteSummary> INoteReader.ListNotes()
    {
        IReadOnlyList<NoteSummary> notes = [];
        Guard(() => notes =
        [
            .. _store.List()
                .Where(note => !IsName(note, ArchiveName))
                .OrderByDescending(note => note.LastModified)
                .Select(note => new NoteSummary(CreateContext(IsName(note, ScratchpadName) ? ScratchpadName : note.Name), new DateTimeOffset(note.LastModified))),
        ]);
        return notes;
    }

    /// <summary>Searches the notes for a plugin, as the search of the page does.</summary>
    IReadOnlyList<NoteMatch> INoteReader.SearchNotes(string text) =>
        [.. Search(text).Select(found => new NoteMatch(CreateContext(found.Name), found.Snippet))];

    /// <summary>Adds a quick note for a plugin. Unlike what is typed into the capture field, the text is taken as it is: a leading dash makes no task of it.</summary>
    NoteWriteResult INoteWriter.AddQuickNote(string text) =>
        text.Trim() is { Length: > 0 } note && Save(new QuickCapture(CaptureKind.QuickNote, note))
            ? NoteWriteResult.Written(CreateContext(ScratchpadName))
            : NoteWriteResult.Failed(HasError ? SaveState : "There is nothing to note.");

    /// <summary>Creates a note for a plugin, next to what is open: the page stays where the user left it.</summary>
    NoteWriteResult INoteWriter.CreateNote(string title, string markdown, string folder)
    {
        var leaf = ToFileName(title);
        var parent = string.Join(NotePath.Separator, folder.Split(NotePath.Separator).Select(part => part.Trim()).Where(part => part.Length > 0));
        if (leaf.Length == 0)
        {
            return NoteWriteResult.Failed($"\"{title}\" has nothing in it that a file can be named with.");
        }

        if (parent.Length > 0 && !NotePath.IsValid(parent))
        {
            return NoteWriteResult.Failed($"\"{folder}\" cannot be used as a folder.");
        }

        string? name = null;
        var written = Guard(() =>
        {
            // The scratchpad and the archive are taken even before they exist.
            var taken = _store.List().Select(note => note.Name).Append(ScratchpadName).Append(ArchiveName);
            name = FreeName(parent, leaf, taken);
            Write(name, markdown.ReplaceLineEndings("\n"));
            RefreshList();
        });

        return written && name is not null
            ? NoteWriteResult.Written(CreateContext(name))
            : NoteWriteResult.Failed(HasError ? SaveState : "The note could not be written.");
    }

    // What a file name cannot hold is left out, and so is the separator, which would name a folder.
    private static string ToFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var kept = new string([.. title.Where(character => character != NotePath.Separator && character != '\\' && Array.IndexOf(invalid, character) < 0 && !char.IsControl(character))]);
        return kept.Trim().Trim('.').Trim();
    }

    private NoteContext CreateContext(string name) =>
        new(name == ScratchpadName ? ScratchpadTitle : NotePath.Leaf(name), NotePath.Folder(name), _store.GetFilePath(name));

    /// <summary>Keeps the width the user dragged the list to; null puts it back to the width it has to begin with.</summary>
    public void SaveListWidth(double? width) => Guard(() =>
    {
        double? wanted = width is { } given ? Math.Round(Math.Clamp(given, MinListWidth, MaxListWidth)) : null;
        if (wanted != _settings.Current.ListWidth)
        {
            _settings.Current.ListWidth = wanted;
            _settings.Save();
        }
    });

    /// <summary>Shows a folder in the file manager.</summary>
    public void OpenFolderExternally(string path) => Guard(() => _store.OpenFolder(path));

    /// <summary>
    /// Deletes a folder that is empty, and asks first for one that is not: <see cref="PendingDeletion"/>
    /// then says what would go with it.
    /// </summary>
    public void RequestDeleteFolder(string path) => Guard(() =>
    {
        var folders = _store.ListFolders().Count(folder => !string.Equals(folder, path, NotePath.Comparison) && NotePath.IsWithin(folder, path));
        var notes = _store.List().Count(note => NotePath.IsWithin(NotePath.Folder(note.Name), path));
        if (folders + notes == 0)
        {
            DeleteFolder(path);
            return;
        }

        string?[] parts = [folders > 0 ? Count(folders, "subfolder") : null, notes > 0 ? Count(notes, "note") : null];
        PendingDeletion = new FolderDeletion(
            path,
            NotePath.Leaf(path),
            $"{string.Join(" and ", parts.Where(part => part is not null))} {(folders + notes == 1 ? "goes" : "go")} to {(OperatingSystem.IsWindows() ? "the Windows recycle bin" : "the trash")}.");

        static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";
    });

    /// <summary>Moves a note to the recycle bin; from the open one the page returns to the scratchpad, which cannot be deleted.</summary>
    public void Delete(string name)
    {
        if (IsReserved(name))
        {
            return;
        }

        var isOpen = name == _selectedName;
        if (!isOpen)
        {
            CommitEditing();
        }

        Guard(() =>
        {
            if (isOpen)
            {
                Blocks.Clear();
            }

            _store.Delete(name);
            if (isOpen)
            {
                _selectedName = ScratchpadName;
                LoadSelected();
            }

            RefreshList();
        });
    }

    /// <summary>Moves a folder to the recycle bin with everything in it.</summary>
    public void DeleteFolder(string path)
    {
        CommitEditing();
        Guard(() =>
        {
            var holdsOpenNote = !IsScratchpad && NotePath.IsWithin(NotePath.Folder(_selectedName), path);
            if (holdsOpenNote)
            {
                Blocks.Clear();
            }

            _store.DeleteFolder(path);
            if (_expanded.RemoveWhere(folder => NotePath.IsWithin(folder, path)) > 0)
            {
                SaveExpanded();
            }

            if (holdsOpenNote)
            {
                _selectedName = ScratchpadName;
                LoadSelected();
            }

            RefreshList();
        });
    }

    /// <summary>
    /// Moves a note or a folder into another folder, or to the top level with <see cref="NotePath.Root"/>.
    /// Returns false, leaving everything as it was, if it cannot be there.
    /// </summary>
    public bool Move(string path, bool isFolder, string targetFolder)
    {
        if (string.Equals(NotePath.Folder(path), targetFolder, NotePath.Comparison))
        {
            return true;
        }

        if (!isFolder && IsReserved(path))
        {
            return false;
        }

        CommitEditing();
        var newPath = NotePath.Combine(targetFolder, NotePath.Leaf(path));
        var moved = false;
        Guard(() =>
        {
            if (isFolder && NotePath.IsWithin(targetFolder, path))
            {
                ShowError("A folder cannot be moved into itself");
                return;
            }

            var before = LinkedNames();
            moved = isFolder ? _store.RenameFolder(path, newPath) : !IsReserved(newPath) && _store.Rename(path, newPath);
            if (!moved)
            {
                ShowError(isFolder ? "There is a folder with this name already" : "There is a note with this title already");
                return;
            }

            if (isFolder)
            {
                FolderMoved(path, newPath);
            }
            else if (path == _selectedName)
            {
                _selectedName = newPath;
                ShowLocation();
            }

            Expand(targetFolder);
            ShowSaved();
            RefreshList();
            KeepLinks(before, note => isFolder
                ? InMovedFolder(note, path, newPath)
                : string.Equals(note, path, NotePath.Comparison) ? newPath : note);
        });
        return moved;
    }

    /// <summary>Where a row of the list can be moved to: every folder but the one it is in, and for a folder but itself and what is in it.</summary>
    public IReadOnlyList<NoteMoveTarget> GetMoveTargets(NoteListItemViewModel item)
    {
        var targets = new List<NoteMoveTarget>();
        if (!item.CanMove)
        {
            return targets;
        }

        Guard(() =>
        {
            var current = NotePath.Folder(item.Name);
            if (current.Length > 0)
            {
                targets.Add(new NoteMoveTarget(NotePath.Root, TopLevelTitle));
            }

            targets.AddRange(_store.ListFolders()
                .Where(folder => !string.Equals(folder, current, NotePath.Comparison) && !(item.IsFolder && NotePath.IsWithin(folder, item.Name)))
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .Select(folder => new NoteMoveTarget(folder, FormatFolder(folder))));
        });
        return targets;
    }

    public bool HasBacklinks => Backlinks.Count > 0;

    [RelayCommand]
    private void OpenBacklink(Backlink note) => Open(note.Name);

    [RelayCommand]
    private void Select(NoteListItemViewModel item)
    {
        if (item.IsFolder)
        {
            // A click on a folder shows or hides what is in it; the open note stays open.
            if (!_expanded.Remove(item.Name))
            {
                _expanded.Add(item.Name);
            }

            Guard(() =>
            {
                SaveExpanded();
                RefreshList();
            });
            return;
        }

        CommitEditing();
        _selectedName = item.Name;
        Guard(() =>
        {
            LoadSelected();
            RefreshList();
        });
    }

    [RelayCommand]
    private void NewNote() => NewNoteIn(NotePath.Root);

    [RelayCommand]
    private void NewFolder() => NewFolderIn(NotePath.Root);

    /// <summary>Closes every folder, which leaves the top level to look over.</summary>
    [RelayCommand]
    private void CollapseAll() => Guard(() =>
    {
        if (_expanded.Count > 0)
        {
            _expanded.Clear();
            SaveExpanded();
            RefreshList();
        }
    });

    [RelayCommand]
    private void DeleteNote()
    {
        if (!IsScratchpad)
        {
            Delete(_selectedName);
        }
    }

    [RelayCommand]
    private void ConfirmDeletion()
    {
        var deletion = PendingDeletion;
        PendingDeletion = null;
        if (deletion is not null)
        {
            DeleteFolder(deletion.Path);
        }
    }

    [RelayCommand]
    private void CancelDeletion() => PendingDeletion = null;

    [RelayCommand]
    private void AddBlock()
    {
        CommitEditing();
        var block = CreateBlock(new MarkdownBlock(string.Empty, Blocks.Count > 0 ? 1 : 0));
        block.IsEditing = true;
        Blocks.Add(block);
    }

    [RelayCommand]
    private void TogglePin()
    {
        IsPinned = !IsPinned;
        Guard(() =>
        {
            _settings.Current.PinTasks = IsPinned;
            _settings.Save();
            UpdateCard();
        });
    }

    [RelayCommand]
    private void OpenExternally()
    {
        CommitEditing();
        Guard(() =>
        {
            // The scratchpad exists as a file only once something was written to it.
            if (_store.Read(_selectedName) is null)
            {
                Write(_selectedName, _knownText);
            }

            _store.OpenInEditor(_selectedName);
        });
    }

    [RelayCommand]
    private void OpenFolder() => OpenFolderExternally(NotePath.Root);

    [RelayCommand]
    private void OpenSettings() => _commands?.OpenSettings();

    public static string FormatDate(DateTime modified, DateTime now)
    {
        var days = (now.Date - modified.Date).Days;
        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            _ => modified.ToString(modified.Year == now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture),
        };
    }

    partial void OnSearchTextChanged(string value) => Guard(RefreshList);

    private void ToggleTask(BlockViewModel block, int lineIndex)
    {
        CommitEditing();
        if (!Blocks.Contains(block))
        {
            return;
        }

        var lines = block.Source.Text.Split('\n');
        lines[lineIndex] = MarkdownLine.ToggleTask(lines[lineIndex]);
        Guard(() => ApplyChange(block, string.Join('\n', lines)));
    }

    private void ApplyChange(BlockViewModel block, string newText)
    {
        var onDisk = ReadSelected();
        string updated;
        if (onDisk == _knownText)
        {
            var sources = Blocks
                .Select(candidate => candidate == block ? candidate.Source with { Text = newText } : candidate.Source)
                .Where(source => source.Text.Length > 0)
                .ToList();

            // If the first block was removed, the next one must not bring its spacing to the top of the note.
            if (newText.Length == 0 && Blocks[0] == block && sources.Count > 0)
            {
                sources[0] = sources[0] with { BlankLinesBefore = block.Source.BlankLinesBefore };
            }

            updated = MarkdownDocument.Join(sources);
        }
        else if (block.Source.Text.Length > 0 && CountOccurrences(onDisk, block.Source.Text) == 1)
        {
            // The note was changed elsewhere in the meantime: only the edited block is replaced in the new text.
            updated = onDisk.Replace(block.Source.Text, newText, StringComparison.Ordinal);
        }
        else
        {
            // The block cannot be located any more; appending it keeps both the other change and this one.
            updated = newText.Length > 0 ? $"{onDisk.TrimEnd('\n')}\n\n{newText}\n" : onDisk;
        }

        Write(_selectedName, updated);
        Load(updated);
        AfterWrite();
    }

    /// <summary>
    /// Completed tasks stay visible for the rest of the day and leave the scratchpad once the day has changed.
    /// </summary>
    private void TidyUpCompletedTasks()
    {
        var settings = _settings.Current;
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        var todayText = today.ToString(ScratchpadDocument.DateFormat, CultureInfo.InvariantCulture);
        if (settings.LastCleanupDate == todayText)
        {
            return;
        }

        var isNewDay = DateOnly.TryParseExact(settings.LastCleanupDate, ScratchpadDocument.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var lastDay) && lastDay < today;
        if (isNewDay && _store.Read(ScratchpadName) is { } text && ScratchpadDocument.RemoveCompletedTasks(text) is { Removed.Count: > 0 } result)
        {
            if (settings.CompletedTasks == CompletedTaskHandling.Archive)
            {
                // The tasks were completed on the last day Meerkat ran at the latest.
                Write(ArchiveName, ScratchpadDocument.AddToArchive(_store.Read(ArchiveName) ?? string.Empty, lastDay, result.Removed));
            }

            Write(ScratchpadName, result.Text);
        }

        settings.LastCleanupDate = todayText;
        _settings.Save();

        // Which date line counts as "today" has changed, so the open scratchpad is rendered anew.
        if (isNewDay && IsScratchpad && !Blocks.Any(block => block.IsEditing))
        {
            Blocks.Clear();
            Load(ReadSelected());
        }
    }

    private void LoadSelected()
    {
        IsScratchpad = _selectedName == ScratchpadName;
        Title = IsScratchpad ? ScratchpadTitle : NotePath.Leaf(_selectedName);
        ShowLocation();
        Blocks.Clear();
        Load(ReadSelected());
        ShowSaved();
    }

    /// <summary>Says where the open note is: its path in the footer, the folders it is in next to its title.</summary>
    private void ShowLocation()
    {
        PathText = _store.GetDisplayPath(_selectedName);
        FolderText = IsScratchpad ? string.Empty : FormatFolder(NotePath.Folder(_selectedName));
    }

    private string ReadSelected() => _store.Read(_selectedName) ?? (_selectedName == ScratchpadName ? ScratchpadDocument.Empty : string.Empty);

    /// <summary>Shows a text, keeping the blocks that did not change so that the view does not rebuild them.</summary>
    private void Load(string text)
    {
        _knownText = text;
        var updated = MarkdownDocument.Split(text);

        var prefix = 0;
        while (prefix < Blocks.Count && prefix < updated.Count && Blocks[prefix].Source == updated[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (prefix + suffix < Math.Min(Blocks.Count, updated.Count) && Blocks[^(suffix + 1)].Source == updated[^(suffix + 1)])
        {
            suffix++;
        }

        for (var index = Blocks.Count - suffix - 1; index >= prefix; index--)
        {
            Blocks.RemoveAt(index);
        }

        for (var index = prefix; index < updated.Count - suffix; index++)
        {
            Blocks.Insert(index, CreateBlock(updated[index]));
        }
    }

    private BlockViewModel CreateBlock(MarkdownBlock source)
    {
        // Quick notes are grouped by day under a line with the date, which reads better as "Yesterday" or "Mon, 23 Nov".
        if (IsScratchpad
            && source is { Kind: BlockKind.Heading, HeadingLevel: 3 }
            && DateOnly.TryParseExact(source.HeadingText, ScratchpadDocument.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
            var label = today.DayNumber - day.DayNumber == 1
                ? "Yesterday"
                : day.ToString(day.Year == today.Year ? "ddd, d MMM" : "ddd, d MMM yyyy", CultureInfo.InvariantCulture);
            return new BlockViewModel(source, ToggleTask, label, isHidden: day == today);
        }

        return new BlockViewModel(source, ToggleTask);
    }

    private void RefreshList()
    {
        var notes = _store.List();
        var count = notes.Count(note => !IsReserved(note.Name));
        Summary = count == 1 ? "scratchpad and 1 note" : $"scratchpad and {count} notes";
        var search = SearchText.Trim();

        // What a search found is listed without the folders, which would only be in the way of the result.
        var items = search.Length > 0 ? BuildFlatList(notes, search) : BuildTree(notes);

        // The scratchpad can be linked to before anything was written to it.
        var names = notes.Select(note => note.Name).Append(ScratchpadName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        var linked = string.Join('\n', names.Prepend(_selectedName));
        if (linked != _linked)
        {
            _linked = linked;
            Links = new NoteLinks(names, _selectedName, _store.Read);
        }

        // Which notes link to the open one changes with what is written in any other note.
        var written = string.Join('\n', notes
            .Where(note => !IsName(note, _selectedName))
            .Select(note => $"{note.Name}\t{note.LastModified.Ticks}")
            .Order(StringComparer.Ordinal)
            .Prepend(_selectedName));
        if (written != _backlinked)
        {
            _backlinked = written;
            Backlinks = FindBacklinks(notes, names);
            BacklinksTitle = Backlinks.Count == 1 ? "Linked from 1 note" : $"Linked from {Backlinks.Count} notes";
        }

        // Files change often while typing; an unchanged list is left alone to avoid needless redraws.
        if (!Notes.SequenceEqual(items))
        {
            Notes.Clear();
            foreach (var item in items)
            {
                Notes.Add(item);
            }
        }
    }

    /// <summary>The notes with a link that leads to the open note, by title, each with the first line that has one.</summary>
    private List<Backlink> FindBacklinks(IReadOnlyList<NoteInfo> notes, IReadOnlyList<string> names)
    {
        var found = new List<Backlink>();
        foreach (var note in notes.Where(note => !IsName(note, _selectedName)))
        {
            if (_store.Read(note.Name) is not { } text || !text.Contains("[[", StringComparison.Ordinal))
            {
                continue;
            }

            // Where a link leads depends on the note it is in.
            var links = new NoteLinks(names, note.Name);
            var line = NoteLinks.Find(text)
                .Where(link => string.Equals(links.Resolve(link.Target), _selectedName, StringComparison.OrdinalIgnoreCase))
                .Select(link => link.Line)
                .FirstOrDefault();
            if (line is not null)
            {
                var isScratchpad = IsName(note, ScratchpadName);
                found.Add(new Backlink(
                    note.Name,
                    isScratchpad ? ScratchpadTitle : NotePath.Leaf(note.Name),
                    FormatFolder(NotePath.Folder(note.Name)),

                    // As the line reads on the page: without brackets, stars and other signs of Markdown.
                    string.Concat(MarkdownInline.Parse(MarkdownLine.Parse(line).Text.Trim()).Select(run => run.Text))));
            }
        }

        return [.. found.OrderBy(note => note.Title, StringComparer.OrdinalIgnoreCase).ThenBy(note => note.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The scratchpad and the notes of all folders that hold what is searched for; all of them without a search.</summary>
    private List<NoteListItemViewModel> BuildFlatList(IReadOnlyList<NoteInfo> notes, string search)
    {
        var now = _time.GetLocalNow().DateTime;
        var scratchpad = notes.FirstOrDefault(note => IsName(note, ScratchpadName));

        // The scratchpad is always listed; while searching it says whether it holds what is searched for.
        var items = new List<NoteListItemViewModel> { CreateScratchpadItem(scratchpad, now, scratchpad is null ? null : FindSnippet(_store.Read(scratchpad.Name), search)) };
        foreach (var note in notes.Where(note => !IsReserved(note.Name)).OrderByDescending(note => note.LastModified))
        {
            var snippet = search.Length == 0 ? null : FindSnippet(_store.Read(note.Name), search);
            if (search.Length == 0 || snippet is not null || note.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                // Without the tree around it, the row has to say itself which folder the note is in.
                var folder = NotePath.Folder(note.Name);
                items.Add(new NoteListItemViewModel(
                    note.Name,
                    NotePath.Leaf(note.Name),
                    FormatDate(note.LastModified, now),
                    IsScratchpad: false,
                    note.Name == _selectedName,
                    snippet,
                    Location: folder.Length == 0 ? null : FormatFolder(folder)));
            }
        }

        return items;
    }

    /// <summary>The scratchpad, then level by level the folders by name and the notes with the ones changed last first.</summary>
    private List<NoteListItemViewModel> BuildTree(IReadOnlyList<NoteInfo> notes)
    {
        var now = _time.GetLocalNow().DateTime;
        var folders = _store.ListFolders();
        var others = notes.Where(note => !IsReserved(note.Name)).ToList();
        var items = new List<NoteListItemViewModel> { CreateScratchpadItem(notes.FirstOrDefault(note => IsName(note, ScratchpadName)), now, snippet: null) };
        AddLevel(NotePath.Root, 0);
        return items;

        void AddLevel(string parent, int depth)
        {
            foreach (var folder in folders
                         .Where(folder => string.Equals(NotePath.Folder(folder), parent, NotePath.Comparison))
                         .OrderBy(NotePath.Leaf, StringComparer.CurrentCultureIgnoreCase))
            {
                var isExpanded = _expanded.Contains(folder);
                var held = others.Count(note => NotePath.IsWithin(NotePath.Folder(note.Name), folder));
                items.Add(new NoteListItemViewModel(
                    folder,
                    NotePath.Leaf(folder),
                    held.ToString(CultureInfo.InvariantCulture),
                    IsScratchpad: false,
                    IsSelected: !isExpanded && !IsScratchpad && NotePath.IsWithin(NotePath.Folder(_selectedName), folder),
                    Depth: depth,
                    IsFolder: true,
                    IsExpanded: isExpanded,
                    IsRenaming: string.Equals(folder, _renamingFolder, NotePath.Comparison)));
                if (isExpanded)
                {
                    AddLevel(folder, depth + 1);
                }
            }

            foreach (var note in others
                         .Where(note => string.Equals(NotePath.Folder(note.Name), parent, NotePath.Comparison))
                         .OrderByDescending(note => note.LastModified))
            {
                items.Add(new NoteListItemViewModel(note.Name, NotePath.Leaf(note.Name), FormatDate(note.LastModified, now), IsScratchpad: false, note.Name == _selectedName, Depth: depth));
            }
        }
    }

    private NoteListItemViewModel CreateScratchpadItem(NoteInfo? scratchpad, DateTime now, string? snippet) => new(
        ScratchpadName,
        ScratchpadTitle,
        scratchpad is null ? "empty" : FormatDate(scratchpad.LastModified, now),
        IsScratchpad: true,
        _selectedName == ScratchpadName,
        snippet);

    /// <summary>Lists what is in a folder, and in the folders it is in. Returns without saving if it was listed already.</summary>
    private void Expand(string folder)
    {
        var changed = false;
        for (var path = folder; path.Length > 0; path = NotePath.Folder(path))
        {
            changed |= _expanded.Add(path);
        }

        if (changed)
        {
            SaveExpanded();
        }
    }

    private void SaveExpanded()
    {
        _settings.Current.ExpandedFolders = [.. _expanded.Order(StringComparer.OrdinalIgnoreCase)];
        _settings.Save();
    }

    /// <summary>Follows a folder to its new path with what the widget remembers by path: the open note and the folders listed.</summary>
    private void FolderMoved(string path, string newPath)
    {
        if (!IsScratchpad && NotePath.IsWithin(NotePath.Folder(_selectedName), path))
        {
            _selectedName = NotePath.Rebase(_selectedName, path, newPath);
            ShowLocation();
        }

        var within = _expanded.Where(folder => NotePath.IsWithin(folder, path)).ToList();
        if (within.Count > 0)
        {
            _expanded.ExceptWith(within);
            _expanded.UnionWith(within.Select(folder => NotePath.Rebase(folder, path, newPath)));
            SaveExpanded();
        }
    }

    /// <summary>The notes a link can name or stand in, before something is renamed or moved.</summary>
    private List<string> LinkedNames() =>
        [.. _store.List().Select(note => note.Name).Append(ScratchpadName).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static string InMovedFolder(string note, string folder, string newFolder) =>
        NotePath.IsWithin(NotePath.Folder(note), folder) ? NotePath.Rebase(note, folder, newFolder) : note;

    /// <summary>
    /// Writes the links anew that would lead nowhere or to another note after notes were renamed or
    /// moved, in every note that has one, so that they lead where they led before. A link that names a
    /// note by its title alone finds a moved note by itself and is left as it was written.
    /// </summary>
    /// <param name="before">The notes as they were named before.</param>
    /// <param name="moved">Says how a note of before is named now.</param>
    private void KeepLinks(IReadOnlyList<string> before, Func<string, string> moved)
    {
        var wrote = false;
        var after = before.Select(moved).ToList();
        foreach (var old in before)
        {
            var name = moved(old);
            if (_store.Read(name) is not { } text || !text.Contains("[[", StringComparison.Ordinal))
            {
                continue;
            }

            var was = new NoteLinks(before, old);
            var now = new NoteLinks(after, name);
            var rewritten = NoteLinks.Retarget(text, target =>
                was.Resolve(target) is { } led && !string.Equals(now.Resolve(target), moved(led), StringComparison.OrdinalIgnoreCase)
                    ? now.Write(moved(led))
                    : null);
            if (rewritten == text)
            {
                continue;
            }

            Write(name, rewritten);
            wrote = true;
            if (name == _selectedName)
            {
                Load(rewritten);
            }
        }

        // The notes that were written are the ones changed last now, which is the order of the list.
        if (wrote)
        {
            RefreshList();
        }
    }

    /// <summary>A name in a folder that nothing has yet: the wanted one, or that with a number.</summary>
    private static string FreeName(string folder, string wanted, IEnumerable<string> existing)
    {
        var taken = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = NotePath.Combine(folder, wanted);
        for (var number = 2; taken.Contains(name); number++)
        {
            name = NotePath.Combine(folder, $"{wanted} {number}");
        }

        return name;
    }

    private static string FormatFolder(string folder) => folder.Replace(NotePath.Separator.ToString(), " › ", StringComparison.Ordinal);

    /// <summary>The scratchpad and the archive are what Meerkat writes to itself, at the top level only.</summary>
    private static bool IsReserved(string name) =>
        string.Equals(name, ScratchpadName, StringComparison.OrdinalIgnoreCase) || string.Equals(name, ArchiveName, StringComparison.OrdinalIgnoreCase);

    private void UpdateCard()
    {
        WidgetStatusCard? card = null;
        if (IsPinned && ScratchpadDocument.GetTasks(_store.Read(ScratchpadName) ?? string.Empty) is { Count: > 0 } tasks)
        {
            var lines = tasks.Take(MaxCardLines).Select(task => new WidgetStatusCardLine(task.Text, task.IsDone)).ToList();
            if (tasks.Count > MaxCardLines)
            {
                lines.Add(new WidgetStatusCardLine($"+{tasks.Count - MaxCardLines} more"));
            }

            card = new WidgetStatusCard($"Tasks · {tasks.Count(task => task.IsDone)} of {tasks.Count} done", lines);
        }

        var isUnchanged = card?.Title == _card?.Title && (card?.Lines ?? []).SequenceEqual(_card?.Lines ?? []);
        if (!isUnchanged)
        {
            _card = card;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Write(string name, string text)
    {
        // The store reports every change, including this one; it must not be mistaken for a change made elsewhere.
        _isWriting = true;
        try
        {
            _store.Write(name, text);
        }
        finally
        {
            _isWriting = false;
        }
    }

    private void AfterWrite()
    {
        ShowSaved();
        RefreshList();
        UpdateCard();
    }

    private void ShowSaved()
    {
        SaveState = SavedText;
        HasError = false;
    }

    /// <summary>Says something that is neither that the note was saved nor that something went wrong, such as what a plugin answered.</summary>
    private void ShowMessage(string message)
    {
        SaveState = message;
        HasError = false;
    }

    private void ShowError(string message)
    {
        SaveState = message;
        HasError = true;
    }

    /// <summary>Runs a file operation; a failure is shown next to the title instead of taking the widget down.</summary>
    private bool Guard(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowError(exception.Message);
            return false;
        }
    }

    private void OnStoreChanged(object? sender, EventArgs e)
    {
        if (!_isWriting)
        {
            Post(Refresh);
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => Post(() =>
    {
        IsPinned = _settings.Current.PinTasks;
        _expanded = new HashSet<string>(_settings.Current.ExpandedFolders, NotePath.Comparer);
        Guard(LoadSelected);
        Refresh();
    });

    private void Post(Action action)
    {
        if (_context is { } context && context != SynchronizationContext.Current)
        {
            context.Post(_ => action(), null);
        }
        else
        {
            action();
        }
    }

    private static bool IsName(NoteInfo note, string name) => string.Equals(note.Name, name, StringComparison.OrdinalIgnoreCase);

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
