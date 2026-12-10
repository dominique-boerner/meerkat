using Meerkat.Abstractions.Accounts;
using Meerkat.Abstractions.Notes;

namespace Meerkat.Abstractions;

/// <summary>
/// What Meerkat opens to plugins beyond a page of their own: the places where a plugin adds to what
/// Meerkat and its widgets already show. A widget asks for it in its constructor like for any other
/// service of the shell; a plugin without a widget gets it in <see cref="IMeerkatPlugin.Load"/>.
/// Whatever is added through it belongs to the plugin it was handed to, and Meerkat names that plugin
/// wherever the addition shows.
/// </summary>
public interface IMeerkatApp
{
    /// <summary>What widgets report, and the actions plugins offer on it.</summary>
    IMeerkatReports Reports { get; }

    /// <summary>What the Notes widget opens to plugins: the menu of a note.</summary>
    IMeerkatNotes Notes { get; }

    /// <summary>
    /// What Meerkat opens to plugins about the machines of the shared list: the actions on a machine.
    /// Meerkat always has it. It came with the contracts 2.1 and has a body so that what implemented this
    /// interface before, such as a stand-in in the tests of a plugin, still builds; that one has none.
    /// </summary>
    IMeerkatMachines Machines => throw new NotSupportedException("This IMeerkatApp does not offer Machines, which came with the contracts 2.1.");

    /// <summary>
    /// The accounts the user entered once for everything that needs an access token. Meerkat always has
    /// it. It came with the contracts 2.5 and has a body for the same reason as <see cref="Machines"/>.
    /// </summary>
    IMeerkatAccounts Accounts => throw new NotSupportedException("This IMeerkatApp does not offer Accounts, which came with the contracts 2.5.");
}

/// <summary>
/// The entry of a plugin that extends Meerkat without adding a widget. Meerkat creates every public
/// class of a plugin that implements it, once at its start, and calls <see cref="Load"/>. The
/// constructor may ask for the same services as that of a widget.
/// </summary>
public interface IMeerkatPlugin
{
    /// <summary>
    /// Called once on the UI thread, before the widgets start. Add what the plugin contributes and
    /// return; work that takes time belongs into what was added, not here. An exception keeps this
    /// class from extending Meerkat and is shown in the settings; nothing else is affected.
    /// </summary>
    void Load(IMeerkatApp app);
}

/// <summary>
/// Something a plugin adds to a place Meerkat opened: an entry with a label that the user starts on
/// one thing, such as an action on a report. Every such place takes the same shape; what differs is
/// the <typeparamref name="TContext"/>, which says what the entry was started on.
/// </summary>
public sealed class Contribution<TContext>
{
    /// <summary>Identifies the contribution among those of the plugin; adding the same id again replaces the earlier one.</summary>
    public required string Id { get; init; }

    /// <summary>What the button or the entry says: "Why?".</summary>
    public required string Label { get; init; }

    /// <summary>
    /// Decides whether the contribution is offered for this thing; without it, it is offered for all.
    /// Called on the UI thread whenever the entries are listed, so keep it cheap. One that throws is
    /// taken as a no.
    /// </summary>
    public Func<TContext, bool>? AppliesTo { get; init; }

    /// <summary>
    /// Does the work once the user asked for it, and says how it went. The message of the result is
    /// shown where the user clicked, the detail below it. Called on the UI thread; an exception is
    /// shown as a failure.
    /// </summary>
    public required Func<TContext, CancellationToken, Task<WidgetActionResult>> Run { get; init; }
}

/// <summary>A place Meerkat opened for contributions of plugins.</summary>
public interface IContributions<TContext>
{
    /// <summary>
    /// Adds a contribution. It stays for as long as Meerkat runs; dispose what is returned to take it
    /// back earlier, as a widget does when it stops.
    /// </summary>
    IDisposable Add(Contribution<TContext> contribution);
}
