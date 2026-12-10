using Meerkat.Abstractions;
using Meerkat.Abstractions.Accounts;
using Meerkat.Abstractions.Notes;
using Meerkat.App.Accounts;
using Meerkat.App.Diagnostics;

namespace Meerkat.App.Overlay;

/// <summary>
/// Everything plugins added to Meerkat, and the <see cref="IMeerkatApp"/> each of them adds it through.
/// Every plugin gets an app of its own, so that Meerkat knows whose every addition is.
/// </summary>
public sealed class MeerkatApps
{
    /// <summary>The owner of what Meerkat's own widgets add.</summary>
    public const string BuiltIn = "Meerkat";

    private readonly WidgetReports _reports;
    private readonly WidgetMachineActions _machines;
    private readonly IMeerkatAccounts _accounts;
    private readonly ErrorLog _errorLog;
    private readonly List<OfferedAction> _actions = [];
    private readonly List<OfferedNoteEntry> _noteMenu = [];
    private INoteWriter? _noteWriter;
    private INoteReader? _noteReader;
    private readonly Dictionary<RunKey, WidgetActionResult> _results = [];
    private readonly Dictionary<RunKey, Task<WidgetActionResult>> _running = [];

    /// <param name="machines">What is offered for a machine; without it, the apps keep a list of their own.</param>
    /// <param name="accounts">The accounts of the user; without them, the apps know of none and take none.</param>
    public MeerkatApps(WidgetReports reports, ErrorLog errorLog, WidgetMachineActions? machines = null, IMeerkatAccounts? accounts = null)
    {
        _accounts = accounts ?? new NoAccounts();
        _reports = reports;
        _machines = machines ?? new WidgetMachineActions(errorLog);
        _errorLog = errorLog;
        reports.Changed += OnReportsChanged;
    }

    private event EventHandler? Changed;

    /// <summary>The app of one plugin, or of Meerkat itself with <see cref="BuiltIn"/>.</summary>
    public IMeerkatApp For(string owner) => new App(this, owner);

    /// <summary>What a plugin added, as lines for the settings: "Why?" on reports.</summary>
    public IReadOnlyList<string> Describe(string owner) =>
    [
        .. _actions.Where(action => action.Owner == owner).Select(action => $"\"{action.Contribution.Label}\" on reports"),
        .. _noteMenu.Where(entry => entry.Owner == owner).Select(entry => $"\"{entry.Contribution.Label}\" in the menu of a note"),
        .. _machines.Describe(owner),
    ];

    private IDisposable AddNoteEntry(string owner, Contribution<NoteContext> contribution)
    {
        ArgumentNullException.ThrowIfNull(contribution);
        var offered = new OfferedNoteEntry(owner, contribution);
        var known = _noteMenu.FindIndex(entry => entry.Owner == owner && entry.Contribution.Id == contribution.Id);
        if (known >= 0)
        {
            _noteMenu[known] = offered;
        }
        else
        {
            _noteMenu.Add(offered);
        }

        return new Withdrawal(() => _noteMenu.Remove(offered));
    }

    private IReadOnlyList<NoteMenuEntry> NoteMenuFor(NoteContext note)
    {
        ArgumentNullException.ThrowIfNull(note);
        return
        [
            .. _noteMenu.Where(entry => Applies(entry, note)).Select(entry => new NoteMenuEntry
            {
                Id = $"{entry.Owner}/{entry.Contribution.Id}",
                Label = entry.Contribution.Label,
                Owner = entry.Owner,
                Run = cancellationToken => RunNoteEntryAsync(entry, note, cancellationToken),
            }),
        ];
    }

    private bool Applies(OfferedNoteEntry entry, NoteContext note)
    {
        try
        {
            return entry.Contribution.AppliesTo?.Invoke(note) ?? true;
        }
        catch (Exception exception)
        {
            _errorLog.Write($"Menu entry '{entry.Contribution.Id}' of '{entry.Owner}' failed to say whether it applies", exception);
            return false;
        }
    }

    private async Task<WidgetActionResult> RunNoteEntryAsync(OfferedNoteEntry entry, NoteContext note, CancellationToken cancellationToken)
    {
        try
        {
            return await entry.Contribution.Run(note, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return WidgetActionResult.Failure("Cancelled.");
        }
        catch (Exception exception)
        {
            // What a plugin throws is its failure, not that of the widget the menu belongs to.
            _errorLog.Write($"Menu entry '{entry.Contribution.Id}' of '{entry.Owner}' failed", exception);
            return WidgetActionResult.Failure($"{entry.Contribution.Label} failed", exception.Message);
        }
    }

    private IDisposable ProvideNoteWriter(INoteWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _noteWriter = writer;
        return new Withdrawal(() =>
        {
            // Only the one who still writes takes it back; a later one stays.
            if (ReferenceEquals(_noteWriter, writer))
            {
                _noteWriter = null;
            }
        });
    }

    private IDisposable ProvideNoteReader(INoteReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _noteReader = reader;
        return new Withdrawal(() =>
        {
            // Only the one who is still asked takes it back; a later one stays.
            if (ReferenceEquals(_noteReader, reader))
            {
                _noteReader = null;
            }
        });
    }

    private IReadOnlyList<T> ReadNotes<T>(string owner, string what, Func<INoteReader, IReadOnlyList<T>> read)
    {
        if (_noteReader is not { } reader)
        {
            return [];
        }

        try
        {
            return read(reader);
        }
        catch (Exception exception)
        {
            // What the widget throws while it reads is its failure, not that of the plugin that asked.
            _errorLog.Write($"{what} for '{owner}' failed", exception);
            return [];
        }
    }

    private NoteWriteResult WriteNote(string owner, string what, Func<INoteWriter, NoteWriteResult> write)
    {
        if (_noteWriter is not { } writer)
        {
            return NoteWriteResult.Failed("The Notes widget is not running, so there is nowhere to write to.");
        }

        try
        {
            return write(writer);
        }
        catch (Exception exception)
        {
            // What the widget throws while it writes is told to the plugin, which tells the user.
            _errorLog.Write($"Writing {what} for '{owner}' failed", exception);
            return NoteWriteResult.Failed(exception.Message);
        }
    }

    private NoteWriteResult AddQuickNote(string owner, string text) =>
        string.IsNullOrWhiteSpace(text)
            ? NoteWriteResult.Failed("There is nothing to note.")
            : WriteNote(owner, "a quick note", writer => writer.AddQuickNote(text.Trim()));

    private NoteWriteResult CreateNote(string owner, string title, string markdown, string folder)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return string.IsNullOrWhiteSpace(title)
            ? NoteWriteResult.Failed("A note needs a title.")
            : WriteNote(owner, $"the note '{title}'", writer => writer.CreateNote(title.Trim(), markdown, folder ?? string.Empty));
    }

    private IDisposable Add(string owner, Contribution<WidgetReportContext> contribution)
    {
        ArgumentNullException.ThrowIfNull(contribution);
        var offered = new OfferedAction(owner, contribution);
        var known = _actions.FindIndex(action => action.Owner == owner && action.Contribution.Id == contribution.Id);
        if (known >= 0)
        {
            // A widget adds its actions whenever it starts; the second time must not make two of them.
            _actions[known] = offered;
        }
        else
        {
            _actions.Add(offered);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return new Withdrawal(() =>
        {
            if (_actions.Remove(offered))
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    private IReadOnlyList<WidgetReportAction> ActionsFor(string widgetId, string reportId)
    {
        // Only what the switch of the user lets out is found here, so it decides what can be acted on as well.
        if (Find(widgetId, reportId) is not { } context)
        {
            return [];
        }

        return
        [
            .. _actions.Where(action => Applies(action, context)).Select(action =>
            {
                var key = new RunKey(widgetId, reportId, action.Owner, action.Contribution.Id);
                return new WidgetReportAction
                {
                    // Two plugins may pick the same id; the owner tells them apart.
                    Id = $"{action.Owner}/{action.Contribution.Id}",
                    Label = action.Contribution.Label,
                    Owner = action.Owner,
                    IsRunning = _running.ContainsKey(key),
                    Result = _results.GetValueOrDefault(key),
                    Run = cancellationToken => RunAsync(key, action, cancellationToken),
                    Dismiss = () =>
                    {
                        if (_results.Remove(key))
                        {
                            Changed?.Invoke(this, EventArgs.Empty);
                        }
                    },
                };
            }),
        ];
    }

    private bool Applies(OfferedAction action, WidgetReportContext context)
    {
        try
        {
            return action.Contribution.AppliesTo?.Invoke(context) ?? true;
        }
        catch (Exception exception)
        {
            _errorLog.Write($"Action '{action.Contribution.Id}' of '{action.Owner}' failed to say whether it applies", exception);
            return false;
        }
    }

    private Task<WidgetActionResult> RunAsync(RunKey key, OfferedAction action, CancellationToken cancellationToken)
    {
        // A second click while it runs waits for the same answer instead of asking twice.
        if (_running.TryGetValue(key, out var running))
        {
            return running;
        }

        // Asked anew: the report may be gone, or no longer shared, since the button was shown.
        if (Find(key.WidgetId, key.ReportId) is not { } context)
        {
            return Task.FromResult(WidgetActionResult.Failure("This is no longer reported."));
        }

        var task = RunCoreAsync(key, action, context, cancellationToken);
        if (!task.IsCompleted)
        {
            _running[key] = task;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return task;
    }

    private async Task<WidgetActionResult> RunCoreAsync(RunKey key, OfferedAction action, WidgetReportContext context, CancellationToken cancellationToken)
    {
        WidgetActionResult result;
        try
        {
            result = await action.Contribution.Run(context, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = WidgetActionResult.Failure("Cancelled.");
        }
        catch (Exception exception)
        {
            // What a plugin throws is its failure, not that of the widget the button is shown in.
            _errorLog.Write($"Action '{action.Contribution.Id}' of '{action.Owner}' failed", exception);
            result = WidgetActionResult.Failure($"{action.Contribution.Label} failed", exception.Message);
        }

        _running.Remove(key);

        // It took time: what is gone by now has nowhere to show an answer.
        if (Find(key.WidgetId, key.ReportId) is not null)
        {
            _results[key] = result;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    private WidgetReportContext? Find(string widgetId, string reportId) =>
        _reports.All().FirstOrDefault(source => source.WidgetId == widgetId) is { } source
        && source.Reports.FirstOrDefault(report => report.Id == reportId) is { } report
            ? new WidgetReportContext(source.WidgetId, source.WidgetTitle, report)
            : null;

    private void OnReportsChanged(object? sender, EventArgs e)
    {
        // An answer is about a report; once that is gone, or no longer shared, so is the answer.
        var there = _reports.All().SelectMany(source => source.Reports.Select(report => (source.WidgetId, report.Id))).ToHashSet();
        foreach (var key in _results.Keys.Where(key => !there.Contains((key.WidgetId, key.ReportId))).ToList())
        {
            _results.Remove(key);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private readonly record struct RunKey(string WidgetId, string ReportId, string Owner, string ActionId);

    private sealed record OfferedAction(string Owner, Contribution<WidgetReportContext> Contribution);

    private sealed record OfferedNoteEntry(string Owner, Contribution<NoteContext> Contribution);

    private sealed class Withdrawal(Action withdraw) : IDisposable
    {
        public void Dispose() => withdraw();
    }

    private sealed class App(MeerkatApps apps, string owner) : IMeerkatApp, IMeerkatReports, IContributions<WidgetReportContext>, IMeerkatNotes, IContributions<NoteContext>, IMeerkatMachines, IMachineActions
    {
        public event EventHandler? Changed
        {
            add => apps.Changed += value;
            remove => apps.Changed -= value;
        }

        public IMeerkatReports Reports => this;

        public IContributions<WidgetReportContext> Actions => this;

        public IReadOnlyList<WidgetReportSource> All() => apps._reports.All();

        public IReadOnlyList<WidgetReportAction> ActionsFor(string widgetId, string reportId) => apps.ActionsFor(widgetId, reportId);

        public IDisposable Add(Contribution<WidgetReportContext> contribution) => apps.Add(owner, contribution);

        public IMeerkatNotes Notes => this;

        public IContributions<NoteContext> NoteMenu => this;

        public IReadOnlyList<NoteMenuEntry> NoteMenuFor(NoteContext note) => apps.NoteMenuFor(note);

        public IDisposable Add(Contribution<NoteContext> contribution) => apps.AddNoteEntry(owner, contribution);

        public bool CanWrite => apps._noteWriter is not null;

        public NoteWriteResult AddQuickNote(string text) => apps.AddQuickNote(owner, text);

        public NoteWriteResult CreateNote(string title, string markdown, string folder = "") => apps.CreateNote(owner, title, markdown, folder);

        public IDisposable Provide(INoteWriter writer) => apps.ProvideNoteWriter(writer);

        public bool CanRead => apps._noteReader is not null;

        public IReadOnlyList<NoteSummary> ListNotes() => apps.ReadNotes(owner, "Listing the notes", reader => reader.ListNotes());

        public IReadOnlyList<NoteMatch> SearchNotes(string text) =>
            string.IsNullOrWhiteSpace(text) ? [] : apps.ReadNotes(owner, "Searching the notes", reader => reader.SearchNotes(text.Trim()));

        public IDisposable Provide(INoteReader reader) => apps.ProvideNoteReader(reader);

        public IMeerkatMachines Machines => this;

        event EventHandler? IMeerkatMachines.Changed
        {
            add => apps._machines.Changed += value;
            remove => apps._machines.Changed -= value;
        }

        IMachineActions IMeerkatMachines.Actions => this;

        public IReadOnlyList<WidgetMachineActionOffer> ActionsFor(WidgetMachine machine) => apps._machines.For(machine);

        public IDisposable Add(MachineAction action) => apps._machines.Add(owner, action);

        public IMeerkatAccounts Accounts { get; } = new OwnedAccounts(apps._accounts, owner);
    }

    /// <summary>
    /// The accounts as one plugin sees them: the same accounts, and Meerkat knows who asks. So the field
    /// says who gets what is chosen, and the page Accounts says who uses what.
    /// </summary>
    private sealed class OwnedAccounts(IMeerkatAccounts accounts, string owner) : IMeerkatAccounts
    {
        public event EventHandler? Changed
        {
            add => accounts.Changed += value;
            remove => accounts.Changed -= value;
        }

        public string? Recipient => owner == BuiltIn ? null : owner;

        public bool CanShow => accounts.CanShow;

        public void Show(string accountId) => accounts.Show(accountId);

        public IReadOnlyList<Account> All() => accounts.All();

        public IReadOnlyList<Account> All(AccountKind kind) => accounts.All(kind);

        public Account? Find(string? id) => accounts.Find(id);

        public AccountCredentials? Read(string? accountId) => accounts.Read(accountId);

        public string? ReadToken(string? accountId) => accounts.ReadToken(accountId);

        public bool HasSecret(string? accountId) => accounts.HasSecret(accountId);

        public AccountAddResult Add(AccountDraft draft) => accounts.Add(draft);

        public AccountAddResult Add(string name, string token) => accounts.Add(name, token);

        public void Uses(IEnumerable<string?> accountIds, string? by = null)
        {
            // What belongs to Meerkat says what it is; a plugin is known by its name unless it names a widget of its own.
            if (accounts is AccountRegistry registry && (by ?? Recipient) is { Length: > 0 } name)
            {
                registry.SetUses($"{owner}/{by}", name, accountIds);
            }
        }
    }

    /// <summary>Stands in where nothing keeps accounts, as in a test of something else.</summary>
    private sealed class NoAccounts : IMeerkatAccounts
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<Account> All() => [];

        public AccountCredentials? Read(string? accountId) => null;

        public AccountAddResult Add(AccountDraft draft) => AccountAddResult.Failed("Accounts cannot be kept here.");
    }
}
