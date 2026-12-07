using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

/// <summary>
/// Windows lets a program take a combination for itself, as long as no other program holds it, and
/// says so at once. So every shortcut gets the combination Meerkat asked for, or none.
/// </summary>
public sealed class WindowsGlobalShortcuts : IGlobalShortcuts, IDisposable
{
    internal const uint WmHotkey = 0x0312;

    // Holding the combination down counts as one press.
    private const uint ModNoRepeat = 0x4000;

    // By the number Windows names the shortcut with when it is pressed.
    private readonly Dictionary<int, GlobalShortcut> _bound = [];

    private MessageWindow? _window;
    private int _suspensions;

    public ShortcutAssignment Assignment => ShortcutAssignment.ByApplication;

    public event EventHandler<ShortcutActivatedEventArgs>? Activated;

    /// <summary>The window Windows sends the presses to.</summary>
    internal IntPtr WindowHandle => (_window ??= new MessageWindow(OnMessage)).Handle;

    public Task<IReadOnlyList<ShortcutBinding>> BindAsync(
        IReadOnlyList<GlobalShortcut> shortcuts,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(shortcuts);
        if (_suspensions == 0)
        {
            Release();
        }

        _bound.Clear();
        var bindings = new List<ShortcutBinding>(shortcuts.Count);
        foreach (var shortcut in shortcuts)
        {
            var number = bindings.Count + 1;

            // While suspended the shortcut is only remembered; it is taken when the suspension ends.
            var isBound = _suspensions > 0 || Take(number, shortcut.PreferredGesture);
            if (isBound)
            {
                _bound[number] = shortcut;
            }

            bindings.Add(new ShortcutBinding(shortcut.Id, isBound ? shortcut.PreferredGesture : null));
        }

        return Task.FromResult<IReadOnlyList<ShortcutBinding>>(bindings);
    }

    /// <summary>
    /// A combination Meerkat holds is swallowed by Windows, so it has to be given back before the user
    /// can press it into a field.
    /// </summary>
    public IDisposable Suspend()
    {
        if (_suspensions++ == 0)
        {
            Release();
        }

        return new Suspension(this);
    }

    public void Dispose()
    {
        if (_window is null)
        {
            return;
        }

        Release();
        _bound.Clear();
        _window.Dispose();
        _window = null;
    }

    private void Resume()
    {
        if (--_suspensions == 0)
        {
            foreach (var (number, shortcut) in _bound)
            {
                Take(number, shortcut.PreferredGesture);
            }
        }
    }

    private void Release()
    {
        foreach (var number in _bound.Keys)
        {
            UnregisterHotKey(WindowHandle, number);
        }
    }

    // The values of ShortcutModifiers are those Windows gives the four modifiers.
    private bool Take(int number, ShortcutGesture gesture) =>
        RegisterHotKey(WindowHandle, number, (uint)gesture.Modifiers | ModNoRepeat, VirtualKeys.Of(gesture.Key));

    private void OnMessage(uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmHotkey && _bound.TryGetValue(wParam.ToInt32(), out var shortcut))
        {
            Activated?.Invoke(this, new ShortcutActivatedEventArgs(shortcut.Id));
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    private sealed class Suspension(WindowsGlobalShortcuts shortcuts) : IDisposable
    {
        private WindowsGlobalShortcuts? _shortcuts = shortcuts;

        public void Dispose()
        {
            _shortcuts?.Resume();
            _shortcuts = null;
        }
    }
}
