using Avalonia.Controls;

namespace Meerkat.Abstractions;

/// <summary>
/// What can be set about a widget, described so that the shell draws the page: every widget then
/// looks alike in the settings, and a widget writes no page of its own for a switch and a choice.
/// There is no save button. The shell calls the setter of an option the moment the user changed it,
/// and the widget stores the value and follows at once.
/// </summary>
public interface IWidgetSettings
{
    /// <summary>What the page is for, in a line below its title: "Which containers Meerkat watches". Null says nothing.</summary>
    string? Description => null;

    /// <summary>
    /// The options, in the order they are shown. Read once when the settings open; what an option
    /// says of its value and of whether it is available is read again after every change and whenever
    /// <see cref="Changed"/> is raised.
    /// </summary>
    IReadOnlyList<WidgetOption> Options => [];

    /// <summary>
    /// A heading above the options that are in view, such as "Show" or "Warn me", for a page whose
    /// section has headings of its own. The shell writes it in capitals, as a section does with
    /// the theme Overlay.ColumnHeader. Null for a page that needs none.
    /// </summary>
    string? OptionsTitle => null;

    /// <summary>
    /// What a list of options cannot say, such as a list of machines or a sign-in, drawn by the widget
    /// itself. The shell shows it at the top of the page, above the options. Called on the UI
    /// thread when the settings open; return a fresh control each time, or null for a widget that needs none.
    /// </summary>
    Control? CreateSection() => null;

    /// <summary>
    /// Raise when the value of an option, or whether one is available, changed for another reason
    /// than the user setting an option on the page, such as a change the section made. Raise it on
    /// the UI thread.
    /// </summary>
    event EventHandler? Changed
    {
        add { }
        remove { }
    }
}

/// <summary>
/// Something that can be set about a widget. It is one of <see cref="WidgetToggleOption"/>,
/// <see cref="WidgetChoiceOption"/>, <see cref="WidgetTextOption"/>, <see cref="WidgetAccountOption"/>,
/// <see cref="WidgetActionOption"/> and <see cref="WidgetListOption"/>; the shell draws each as a row with the title, the
/// hint below it and what sets the value at its right, and a list below its title.
/// </summary>
public abstract class WidgetOption
{
    // Only the kinds the shell knows how to draw.
    private protected WidgetOption()
    {
    }

    /// <summary>What is set, in a few words: "Scan images for vulnerabilities".</summary>
    public required string Title { get; init; }

    /// <summary>What it means, in a line below the title; this is where a tooltip would have been. Null says nothing.</summary>
    public string? Hint { get; init; }

    /// <summary>
    /// True for what few change. The shell folds these away under "Advanced settings", says how many
    /// of them differ from their default, and offers to set them back.
    /// </summary>
    public bool IsAdvanced { get; init; }

    /// <summary>
    /// Whether the option can be set right now; an option that cannot is not shown, such as the
    /// details of something that is switched off. Null for an option that is always there.
    /// </summary>
    public Func<bool>? IsAvailable { get; init; }
}

/// <summary>Something that is on or off, drawn as a switch.</summary>
public sealed class WidgetToggleOption : WidgetOption
{
    /// <summary>Reads the value the widget has stored.</summary>
    public required Func<bool> Get { get; init; }

    /// <summary>Stores the value; the widget follows at once.</summary>
    public required Action<bool> Set { get; init; }

    /// <summary>The value of a widget nobody configured, which "Reset to defaults" returns to.</summary>
    public bool Default { get; init; }
}

/// <summary>One of the answers to a <see cref="WidgetChoiceOption"/>.</summary>
/// <param name="Id">What is stored and handed to the setter; the user never sees it.</param>
/// <param name="Title">What the user reads, in a word or two: "Fast".</param>
public sealed record WidgetChoice(string Id, string Title);

/// <summary>
/// One of a few answers. Up to three are drawn side by side, more as a list to pick from, so keep
/// the titles short.
/// </summary>
public sealed class WidgetChoiceOption : WidgetOption
{
    public required IReadOnlyList<WidgetChoice> Choices { get; init; }

    /// <summary>Reads the <see cref="WidgetChoice.Id"/> of the answer the widget has stored.</summary>
    public required Func<string> Get { get; init; }

    /// <summary>Stores the answer by its <see cref="WidgetChoice.Id"/>; the widget follows at once.</summary>
    public required Action<string> Set { get; init; }

    /// <summary>The <see cref="WidgetChoice.Id"/> of the answer of a widget nobody configured.</summary>
    public required string Default { get; init; }
}

/// <summary>
/// Something that is typed: a folder, an address, a number of seconds. The shell hands over what was
/// typed when the user leaves the field or presses Enter, not at every key.
/// </summary>
public sealed class WidgetTextOption : WidgetOption
{
    /// <summary>Reads the value the widget has stored, as the user would type it.</summary>
    public required Func<string> Get { get; init; }

    /// <summary>
    /// Stores what was typed, or refuses it: return null once it is stored, and otherwise what is wrong
    /// with it in a sentence, which the shell shows below the field. A value that was refused is not stored.
    /// </summary>
    public required Func<string, string?> Set { get; init; }

    /// <summary>The value of a widget nobody configured, which "Reset to defaults" returns to.</summary>
    public string Default { get; init; } = string.Empty;

    /// <summary>Shown in the field while it is empty, such as an example of what to type.</summary>
    public string? Placeholder { get; init; }

    /// <summary>True for what is read letter by letter, such as a path or an address: the field then uses the monospaced font.</summary>
    public bool IsCode { get; init; }
}

/// <summary>
/// An account of the user, for a widget that signs in somewhere: the shell draws the field that
/// offers the accounts of the <see cref="Kind"/> and adds one, see <see cref="Accounts.AccountInput"/>.
/// The widget stores which account was chosen and asks <see cref="Accounts.IMeerkatAccounts.Read"/>
/// for its sign-in details when it needs them. It came with the contracts 2.5. "Reset to defaults" leaves an account as it is: nobody
/// wants to lose access by setting an interval back.
/// </summary>
public sealed class WidgetAccountOption : WidgetOption
{
    /// <summary>Which kind of account the widget needs; the field offers no other. Left out, a token.</summary>
    public Accounts.AccountKind Kind { get; init; }

    /// <summary>
    /// For <see cref="Accounts.AccountKind.KeyFile"/>: what the IDs that go with the file are called,
    /// at most two, such as "Issuer ID" and "Key ID". Left out, the field asks for a first and a second ID.
    /// </summary>
    public IReadOnlyList<string>? IdLabels { get; init; }

    /// <summary>
    /// Which of the <see cref="IdLabels"/> may be left empty, such as "Issuer ID" where a key of one
    /// person has none. Left out, every ID that is named has to be entered.
    /// </summary>
    public IReadOnlyList<string>? OptionalIdLabels { get; init; }

    /// <summary>Reads the <see cref="Accounts.Account.Id"/> of the account the widget has stored; null while it has none.</summary>
    public required Func<string?> Get { get; init; }

    /// <summary>
    /// Stores the account by its <see cref="Accounts.Account.Id"/>; the widget follows at once. Null
    /// when the account that was chosen is gone, such as after the user removed it.
    /// </summary>
    public required Action<string?> Set { get; init; }
}

/// <summary>
/// Something to press on the page: "Test connection", which answers with a line, or a link that opens
/// a page in the browser, such as the one a token is made on. Set either <see cref="Run"/>, drawn as a
/// button, or <see cref="Url"/>, drawn as a link. It came with the contracts 2.5. An action sets
/// nothing, so "Reset to defaults" passes it by.
/// </summary>
public sealed class WidgetActionOption : WidgetOption
{
    /// <summary>What the button or the link says: "Test connection", "Create a token on github.com".</summary>
    public required string Label { get; init; }

    /// <summary>
    /// What the button does. While it runs the button is busy and cannot be pressed again; the rest of
    /// the page stays usable. The <see cref="WidgetActionResult.Message"/> of what it returns is shown
    /// below the button, as good or as bad, until something on the page changes, since it may no longer
    /// hold then; a result without a message shows nothing. An exception is shown as what went wrong,
    /// with its message. The token is cancelled when the settings are closed.
    /// </summary>
    public Func<CancellationToken, Task<WidgetActionResult>>? Run { get; init; }

    /// <summary>The address the link opens in the browser of the user. Nothing happens in Meerkat, so there is no result.</summary>
    public Uri? Url { get; init; }
}

/// <summary>A column of a <see cref="WidgetListOption"/>: one of the texts every entry has.</summary>
/// <param name="Title">What the text is, in a word: "Port". It stands in the empty field a new entry is typed into.</param>
public sealed record WidgetListColumn(string Title)
{
    /// <summary>True for what is read letter by letter, such as a port or an address: it is shown in the monospaced font.</summary>
    public bool IsCode { get; init; }

    /// <summary>True for a few characters, such as a port: the column is narrow then, and the other one takes the room.</summary>
    public bool IsShort { get; init; }
}

/// <summary>
/// A list the user edits by typing: ports to watch, each a number and a name. The shell draws the
/// entries as rows with *Remove* in each, and below them a row of fields that adds one. An entry has
/// one text or two, as many as there are <see cref="Columns"/>; it is not edited in place, but removed
/// and added anew. It came with the contracts 2.5. "Reset to defaults" leaves a list as it is.
/// </summary>
public sealed class WidgetListOption : WidgetOption
{
    /// <summary>What the texts of an entry are, one or two, in the order they are shown.</summary>
    public required IReadOnlyList<WidgetListColumn> Columns { get; init; }

    /// <summary>Reads the entries the widget has stored, in the order they are shown; each has a text for every column.</summary>
    public required Func<IReadOnlyList<IReadOnlyList<string>>> Get { get; init; }

    /// <summary>
    /// Stores a new entry at the end, or refuses it: return null once it is stored, and otherwise what
    /// is wrong with it in a sentence, which the shell shows below the fields. What was typed stays in
    /// the fields then, for the user to correct. The texts are trimmed, one for every column.
    /// </summary>
    public required Func<IReadOnlyList<string>, string?> Add { get; init; }

    /// <summary>
    /// Removes the entry at this place in what <see cref="Get"/> returned; the widget follows at once.
    /// The shell asks nothing before, and offers to undo it: that hands the entry to <see cref="Add"/> again.
    /// </summary>
    public required Action<int> Remove { get; init; }
}
