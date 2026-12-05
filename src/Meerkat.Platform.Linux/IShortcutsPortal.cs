namespace Meerkat.Platform.Linux;

/// <param name="PreferredTrigger">As <see cref="XdgShortcutTrigger"/> writes it, or null for no wish.</param>
internal sealed record PortalShortcut(string Id, string Description, string? PreferredTrigger);

/// <param name="TriggerText">How the desktop describes the keys it bound, for people to read; may be empty.</param>
internal sealed record PortalBinding(string Id, string TriggerText);

internal sealed class PortalException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The "GlobalShortcuts" portal of the desktop, as far as Meerkat uses it.</summary>
internal interface IShortcutsPortal : IAsyncDisposable
{
    /// <summary>The id of a shortcut whose keys were pressed. May come from any thread.</summary>
    event EventHandler<string>? Activated;

    /// <summary>Connects, unless it is connected already.</summary>
    /// <exception cref="PortalException">There is no such portal.</exception>
    Task ConnectAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Opens a session in place of the one before and binds the shortcuts in it, which a session allows
    /// only once. The desktop may ask the user first, so the answer can take as long as they do.
    /// </summary>
    /// <returns>The shortcuts the desktop bound.</returns>
    /// <exception cref="PortalException">The desktop or the user refused.</exception>
    Task<IReadOnlyList<PortalBinding>> BindAsync(IReadOnlyList<PortalShortcut> shortcuts, CancellationToken cancellationToken);
}
