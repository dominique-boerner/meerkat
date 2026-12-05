using Meerkat.App.Diagnostics;
using Meerkat.Platform.Hotkeys;

namespace Meerkat.App.Hotkeys;

/// <summary>A hotkey the shell would like to have.</summary>
/// <param name="Id">Under this the desktop remembers which keys the user gave it.</param>
/// <param name="Description">What the desktop calls it when it asks and in its settings.</param>
/// <param name="Gesture">The combination in the settings of Meerkat; only a wish, see <see cref="IGlobalShortcuts"/>.</param>
public sealed record HotkeyRegistration(string Id, string Description, string Gesture, Action Handler);

/// <summary>
/// The global hotkeys. On Linux the desktop hands them out: Meerkat says which it would like, the desktop
/// asks the user and decides which keys they get, and reports when one is pressed.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

    private readonly IGlobalShortcuts _shortcuts;
    private readonly ErrorLog? _errorLog;
    private readonly Action<Action> _post;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _sync = new();

    private Dictionary<string, Action> _handlers = [];
    private IReadOnlyList<GlobalShortcut> _wanted = [];
    private int _wantedVersion;
    private bool _isBinding;
    private int _suspensions;
    private bool _isDisposed;

    /// <param name="post">Runs an action on the UI thread; the desktop reports on threads of its own.</param>
    public HotkeyService(IGlobalShortcuts shortcuts, ErrorLog? errorLog, Action<Action> post)
    {
        _shortcuts = shortcuts;
        _errorLog = errorLog;
        _post = post;
        _shortcuts.Activated += OnActivated;
        _shortcuts.BindingsChanged += OnBindingsChanged;
    }

    /// <summary>Raised on the UI thread when the desktop answered, or the user changed the keys there.</summary>
    public event EventHandler? Changed;

    /// <summary>Why there are no global hotkeys; null while there is no answer yet and when all is well.</summary>
    public string? Problem { get; private set; }

    /// <summary>Whether the desktop has answered the latest request.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Whether the desktop can show its settings for the hotkeys.</summary>
    public bool CanConfigure => _shortcuts.CanConfigure;

    /// <summary>The keys the desktop gave the hotkey, in its words; empty if there are none.</summary>
    public string TriggerText(string id) =>
        _shortcuts.Bindings.FirstOrDefault(binding => binding.Id == id)?.TriggerText ?? string.Empty;

    /// <summary>Replaces all hotkeys. Returns at once: the desktop may first ask the user.</summary>
    public void Apply(IReadOnlyList<HotkeyRegistration> registrations)
    {
        _handlers = registrations.ToDictionary(registration => registration.Id, registration => registration.Handler);
        var wanted = registrations
            .Select(registration => new GlobalShortcut(
                registration.Id,
                registration.Description,
                HotkeyGesture.TryParse(registration.Gesture, out var gesture) ? gesture : null))
            .ToList();

        lock (_sync)
        {
            if (_isDisposed || (_wantedVersion > 0 && _wanted.SequenceEqual(wanted) && (_isBinding || Problem is null)))
            {
                return;
            }

            _wanted = wanted;
            _wantedVersion++;
            IsAnswered = false;

            // A request that waits for the user is followed by the latest one, not by all in between.
            if (_isBinding)
            {
                return;
            }

            _isBinding = true;
        }

        _ = Task.Run(BindAsync);
    }

    /// <summary>Opens the desktop's settings for the hotkeys of Meerkat.</summary>
    public async Task<bool> ConfigureAsync()
    {
        try
        {
            return await _shortcuts.ConfigureAsync(_lifetime.Token);
        }
        catch (Exception exception)
        {
            _errorLog?.Write("Opening the hotkey settings of the desktop failed", exception);
            return false;
        }
    }

    /// <summary>Ignores pressed hotkeys until the returned handle is disposed, while the user records one.</summary>
    public IDisposable Suspend()
    {
        _suspensions++;
        return new Suspension(this);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        _shortcuts.Activated -= OnActivated;
        _shortcuts.BindingsChanged -= OnBindingsChanged;
        _lifetime.Cancel();
        try
        {
            // On the pool, as the desktop is told asynchronously and this thread waits.
            Task.Run(async () => await _shortcuts.DisposeAsync()).Wait(DisposeTimeout);
        }
        catch (AggregateException exception)
        {
            _errorLog?.Write("Releasing the hotkeys failed", exception);
        }

        _lifetime.Dispose();
    }

    private async Task BindAsync()
    {
        var token = _lifetime.Token;
        while (true)
        {
            IReadOnlyList<GlobalShortcut> wanted;
            int version;
            lock (_sync)
            {
                wanted = _wanted;
                version = _wantedVersion;
            }

            string? problem;
            try
            {
                var result = await _shortcuts.BindAsync(wanted, token).ConfigureAwait(false);
                problem = result.Problem;
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                _errorLog?.Write("Setting up the global hotkeys failed", exception);
                problem = exception.Message;
            }
            catch (Exception)
            {
                // Meerkat is quitting.
                return;
            }

            lock (_sync)
            {
                if (_isDisposed)
                {
                    return;
                }

                if (version != _wantedVersion)
                {
                    continue;
                }

                _isBinding = false;
                Problem = problem;
                IsAnswered = true;
            }

            _post(() => Changed?.Invoke(this, EventArgs.Empty));
            return;
        }
    }

    private void OnActivated(object? sender, string id) => _post(() =>
    {
        if (_suspensions == 0 && !_isDisposed && _handlers.TryGetValue(id, out var handler))
        {
            handler();
        }
    });

    private void OnBindingsChanged(object? sender, EventArgs e) => _post(() => Changed?.Invoke(this, EventArgs.Empty));

    private sealed class Suspension(HotkeyService service) : IDisposable
    {
        private HotkeyService? _service = service;

        public void Dispose()
        {
            if (_service is not null)
            {
                _service._suspensions--;
                _service = null;
            }
        }
    }
}
