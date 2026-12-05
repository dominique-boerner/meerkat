namespace Meerkat.Platform.Hotkeys;

/// <param name="PreferredTrigger">As <see cref="XdgShortcutTrigger"/> writes it, or null for no wish.</param>
public sealed record PortalShortcut(string Id, string Description, string? PreferredTrigger);

public sealed class PortalException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The "GlobalShortcuts" portal of the desktop, as far as Meerkat uses it.</summary>
public interface IShortcutsPortal : IAsyncDisposable
{
    event EventHandler<string>? Activated;

    event EventHandler<IReadOnlyList<BoundShortcut>>? ShortcutsChanged;

    /// <summary>Connects and returns the version of the portal.</summary>
    /// <exception cref="PortalException">There is no such portal.</exception>
    Task<uint> ConnectAsync(CancellationToken cancellationToken);

    /// <summary>Opens a session and binds the hotkeys in it, which a session allows only once.</summary>
    /// <exception cref="PortalException">The desktop or the user refused.</exception>
    Task<IReadOnlyList<BoundShortcut>> BindAsync(IReadOnlyList<PortalShortcut> shortcuts, CancellationToken cancellationToken);

    /// <summary>Shows the desktop's settings for the hotkeys of the session; needs version 2.</summary>
    Task ConfigureAsync(CancellationToken cancellationToken);
}
