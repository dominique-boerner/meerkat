namespace Meerkat.Platform.Linux;

/// <summary>
/// Global shortcuts through the portal of the desktop, which KDE Plasma and GNOME offer. The desktop
/// decides about the keys, not Meerkat: it may ask the user, and it may bind others than were asked for.
/// Where there is no such portal no shortcut is bound, and Meerkat is reached through its tray and
/// through the commands of a second start.
/// </summary>
internal sealed class PortalGlobalShortcuts : IGlobalShortcuts, IAsyncDisposable, IDisposable
{
    // A desktop that does not answer whether it has the portal is treated as one that has none.
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly IShortcutsPortal _portal;
    private readonly Action? _beforeFirstRequest;
    private readonly Action<string>? _log;

    // One change at a time: each of them closes the session of the one before.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IReadOnlyList<PortalShortcut>? _bound;
    private IReadOnlyList<PortalBinding> _answer = [];
    private string? _problem;
    private bool _isPrepared;
    private bool _isDisposed;

    /// <param name="beforeFirstRequest">
    /// What has to be in place before the portal is asked, which is the desktop entry: the portal only
    /// knows an application that has one.
    /// </param>
    /// <param name="log">Told why no shortcut is bound.</param>
    public PortalGlobalShortcuts(IShortcutsPortal portal, Action? beforeFirstRequest = null, Action<string>? log = null)
    {
        _portal = portal;
        _beforeFirstRequest = beforeFirstRequest;
        _log = log;
        _portal.Activated += OnActivated;
    }

    public ShortcutAssignment Assignment => ShortcutAssignment.BySystem;

    public event EventHandler<ShortcutActivatedEventArgs>? Activated;

    public async Task<IReadOnlyList<ShortcutBinding>> BindAsync(IReadOnlyList<GlobalShortcut> shortcuts, CancellationToken cancellationToken = default)
    {
        var wanted = shortcuts
            .Select(shortcut => new PortalShortcut(shortcut.Id, shortcut.Description, XdgShortcutTrigger.Format(shortcut.PreferredGesture)))
            .ToList();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            // The shell sets its shortcuts on many occasions; binding the same again would only bother
            // the desktop, and with it the user.
            if (_bound is null || !_bound.SequenceEqual(wanted))
            {
                _bound = null;
                _answer = [];
                Prepare();
                await ConnectAsync(cancellationToken).ConfigureAwait(false);
                _answer = await _portal.BindAsync(wanted, cancellationToken).ConfigureAwait(false);
                _bound = wanted;
                _problem = null;
            }
        }
        catch (PortalException exception)
        {
            // Asked again next time: the portal may only have been late.
            if (_problem != exception.Message)
            {
                _problem = exception.Message;
                _log?.Invoke(exception.Message);
            }
        }
        finally
        {
            _gate.Release();
        }

        var answered = _answer.ToDictionary(binding => binding.Id, binding => binding.TriggerText);
        return [.. shortcuts.Select(shortcut => new ShortcutBinding(shortcut.Id, GestureOf(shortcut, answered)))];
    }

    /// <summary>
    /// Does nothing: the desktop holds the keys and has no way to let them through for a moment. A
    /// combination that is bound cannot be pressed to assign it anew; another one can.
    /// </summary>
    public IDisposable Suspend() => new Nothing();

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        // Without waiting for the gate: a desktop that still asks the user must not hold up quitting.
        _isDisposed = true;
        _portal.Activated -= OnActivated;
        await _portal.DisposeAsync().ConfigureAwait(false);
    }

    // For a container that is not disposed asynchronously. The desktop drops the session with the
    // connection anyway, so it is not waited for long.
    public void Dispose() => DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));

    // The keys the desktop bound. Its text is written for people; where it does not read like a
    // combination the shortcut is bound all the same, and what was asked for is the best there is to show.
    private static ShortcutGesture? GestureOf(GlobalShortcut shortcut, Dictionary<string, string> answered) =>
        answered.TryGetValue(shortcut.Id, out var text) && text.Length > 0
            ? XdgShortcutTrigger.Read(text) ?? shortcut.PreferredGesture
            : null;

    private void Prepare()
    {
        if (_isPrepared)
        {
            return;
        }

        _isPrepared = true;
        try
        {
            _beforeFirstRequest?.Invoke();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log?.Invoke($"The desktop entry could not be written, so the desktop may not know who asks for shortcuts: {exception.Message}");
        }
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ConnectTimeout);
        try
        {
            await _portal.ConnectAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PortalException("The desktop did not answer whether it offers global shortcuts.");
        }
    }

    private void OnActivated(object? sender, string id) => Activated?.Invoke(this, new ShortcutActivatedEventArgs(id));

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
