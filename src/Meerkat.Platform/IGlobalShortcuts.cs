namespace Meerkat.Platform;

/// <summary>Something Meerkat does when its key combination is pressed, whichever program has the focus.</summary>
/// <param name="Id">Names the shortcut to Meerkat and to the system; it stays the same across starts.</param>
/// <param name="Description">What the shortcut does, for a system that shows its shortcuts to the user.</param>
/// <param name="PreferredGesture">The combination Meerkat asks for.</param>
public sealed record GlobalShortcut(string Id, string Description, ShortcutGesture PreferredGesture);

/// <summary>What the system made of a shortcut.</summary>
/// <param name="Gesture">
/// The combination that triggers it, which a system that assigns the keys itself may have chosen
/// differently; null if the shortcut has none, for example because another program holds it.
/// </param>
public sealed record ShortcutBinding(string Id, ShortcutGesture? Gesture);

public sealed class ShortcutActivatedEventArgs(string id) : EventArgs
{
    public string Id { get; } = id;
}

/// <summary>Who decides which keys trigger a shortcut.</summary>
public enum ShortcutAssignment
{
    /// <summary>
    /// Meerkat: it takes the combination it asks for, unless another program holds it. The user changes
    /// the keys in Meerkat.
    /// </summary>
    ByApplication,

    /// <summary>
    /// The system: Meerkat only wishes for a combination. The system may ask the user, may bind other keys
    /// or none, and the user changes them in the settings of the system.
    /// </summary>
    BySystem,
}

/// <summary>
/// Shortcuts that work in every program. Meerkat hands over all of them at once and is told what came
/// of each: some systems let a program take a combination, others decide themselves and may ask the user.
/// </summary>
public interface IGlobalShortcuts
{
    /// <summary>
    /// Who decides about the keys here, so that Meerkat can tell the user where to change them and what
    /// it means when a shortcut has none.
    /// </summary>
    ShortcutAssignment Assignment { get; }

    /// <summary>May come from any thread.</summary>
    event EventHandler<ShortcutActivatedEventArgs>? Activated;

    /// <summary>
    /// Makes these the shortcuts of Meerkat, in place of those of the call before. Always called from
    /// the same thread.
    /// </summary>
    /// <returns>One binding for every shortcut.</returns>
    Task<IReadOnlyList<ShortcutBinding>> BindAsync(
        IReadOnlyList<GlobalShortcut> shortcuts,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets the combinations through to Meerkat itself until the returned handle is disposed, so that
    /// the user can press one of them to assign it anew.
    /// </summary>
    IDisposable Suspend();
}
