using Meerkat.App.Hotkeys;

namespace Meerkat.Platform.Hotkeys;

/// <summary>A global hotkey Meerkat would like to have.</summary>
/// <param name="Id">Reported when it is pressed; the desktop also remembers the user's choice under it.</param>
/// <param name="Description">Shown by the desktop when it asks the user and in its settings.</param>
/// <param name="PreferredGesture">A wish: the desktop and the user decide which keys it really gets.</param>
public sealed record GlobalShortcut(string Id, string Description, HotkeyGesture? PreferredGesture);

/// <param name="TriggerText">The keys as the desktop words them; empty if none are assigned.</param>
public sealed record BoundShortcut(string Id, string TriggerText);

/// <param name="Problem">Why there are no global hotkeys; null if they were set up.</param>
public sealed record ShortcutBindingResult(IReadOnlyList<BoundShortcut> Bindings, string? Problem)
{
    public bool IsAvailable => Problem is null;
}

/// <summary>
/// Global hotkeys as a Wayland desktop gives them out: an application only asks for them, and the keys are
/// assigned and changed by the user in the desktop. Where that is not offered, the commands of
/// <see cref="Remote.SingleInstance"/> remain, bound by hand to keyboard shortcuts of the desktop.
/// </summary>
public interface IGlobalShortcuts : IAsyncDisposable
{
    /// <summary>Raised with the id of the pressed hotkey, on a thread of its own.</summary>
    event EventHandler<string>? Activated;

    /// <summary>Raised when the user changed the keys in the desktop, on a thread of its own.</summary>
    event EventHandler? BindingsChanged;

    IReadOnlyList<BoundShortcut> Bindings { get; }

    /// <summary>Whether <see cref="ConfigureAsync"/> can show the settings of the desktop.</summary>
    bool CanConfigure { get; }

    /// <summary>
    /// Replaces all hotkeys. The desktop may ask the user first, so this can take as long as they need;
    /// do not wait for it before showing the application.
    /// </summary>
    Task<ShortcutBindingResult> BindAsync(IReadOnlyList<GlobalShortcut> shortcuts, CancellationToken cancellationToken);

    /// <summary>Opens the desktop's settings for the hotkeys of Meerkat. False if it cannot.</summary>
    Task<bool> ConfigureAsync(CancellationToken cancellationToken);
}
