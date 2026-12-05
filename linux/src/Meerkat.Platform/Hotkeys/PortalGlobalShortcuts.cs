namespace Meerkat.Platform.Hotkeys;

/// <summary>Global hotkeys through the portal of the desktop, which KDE Plasma and GNOME offer on Wayland.</summary>
public sealed class PortalGlobalShortcuts : IGlobalShortcuts
{
    private const uint FirstVersionThatConfigures = 2;

    private readonly IShortcutsPortal _portal;

    // One change at a time: each of them closes the session of the one before.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private uint _version;
    private IReadOnlyList<PortalShortcut>? _bound;
    private bool _isDisposed;

    public PortalGlobalShortcuts(IShortcutsPortal portal)
    {
        _portal = portal;
        _portal.Activated += OnActivated;
        _portal.ShortcutsChanged += OnShortcutsChanged;
    }

    public event EventHandler<string>? Activated;

    public event EventHandler? BindingsChanged;

    public IReadOnlyList<BoundShortcut> Bindings { get; private set; } = [];

    public bool CanConfigure => _bound is not null && _version >= FirstVersionThatConfigures;

    /// <summary>
    /// The hotkeys of this desktop. Call <see cref="Startup.DesktopEntry.Install"/> before binding any: the
    /// portal only knows an application that has an entry.
    /// </summary>
    public static PortalGlobalShortcuts Create() => new(new DBusShortcutsPortal(LinuxApplication.Id));

    public async Task<ShortcutBindingResult> BindAsync(IReadOnlyList<GlobalShortcut> shortcuts, CancellationToken cancellationToken)
    {
        var wanted = shortcuts
            .Select(shortcut => new PortalShortcut(
                shortcut.Id,
                shortcut.Description,
                shortcut.PreferredGesture is { } gesture ? XdgShortcutTrigger.Format(gesture) : null))
            .ToList();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            // The shell applies its hotkeys on many occasions; binding the same again would only bother the desktop.
            if (_bound is not null && _bound.SequenceEqual(wanted))
            {
                return new ShortcutBindingResult(Bindings, Problem: null);
            }

            _bound = null;
            _version = await _portal.ConnectAsync(cancellationToken).ConfigureAwait(false);
            Bindings = await _portal.BindAsync(wanted, cancellationToken).ConfigureAwait(false);
            _bound = wanted;
            return new ShortcutBindingResult(Bindings, Problem: null);
        }
        catch (PortalException exception)
        {
            Bindings = [];
            return new ShortcutBindingResult([], exception.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> ConfigureAsync(CancellationToken cancellationToken)
    {
        if (!CanConfigure)
        {
            return false;
        }

        try
        {
            await _portal.ConfigureAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (PortalException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        // Without waiting for the gate: a desktop that still asks the user must not hold up quitting.
        _isDisposed = true;
        _portal.Activated -= OnActivated;
        _portal.ShortcutsChanged -= OnShortcutsChanged;
        await _portal.DisposeAsync().ConfigureAwait(false);
    }

    private void OnActivated(object? sender, string id) => Activated?.Invoke(this, id);

    private void OnShortcutsChanged(object? sender, IReadOnlyList<BoundShortcut> bindings)
    {
        Bindings = bindings;
        BindingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
