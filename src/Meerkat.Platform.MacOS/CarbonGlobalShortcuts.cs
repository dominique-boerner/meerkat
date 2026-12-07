using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// Global shortcuts through the hotkeys of Carbon, which every app may register and which need no permission
/// of the user, unlike watching the keyboard. As on Windows, Meerkat takes a combination for itself unless
/// another program holds it, and is told so at once.
/// </summary>
public sealed class CarbonGlobalShortcuts : IGlobalShortcuts, IDisposable
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";

    private const uint Signature = 0x4D4B4154; // 'MKAT'
    private const uint KeyboardClass = 0x6B657962; // 'keyb'
    private const uint HotKeyPressed = 5;
    private const uint DirectObject = 0x2D2D2D2D; // '----'
    private const uint HotKeyIdType = 0x686B6964; // 'hkid'
    private const int EventNotHandled = -9874;

    private const uint CommandKey = 0x0100;
    private const uint ShiftKey = 0x0200;
    private const uint OptionKey = 0x0800;
    private const uint ControlKey = 0x1000;

    // Carbon calls a plain function; it finds the instance here. There is one per process.
    private static CarbonGlobalShortcuts? s_current;

    // By the number Carbon names the shortcut with when it is pressed.
    private readonly Dictionary<uint, GlobalShortcut> _bound = [];
    private readonly Dictionary<uint, nint> _registered = [];

    private nint _handler;
    private int _suspensions;

    public ShortcutAssignment Assignment => ShortcutAssignment.ByApplication;

    public event EventHandler<ShortcutActivatedEventArgs>? Activated;

    public Task<IReadOnlyList<ShortcutBinding>> BindAsync(
        IReadOnlyList<GlobalShortcut> shortcuts,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(shortcuts);
        InstallHandler();
        if (_suspensions == 0)
        {
            Release();
        }

        _bound.Clear();
        var bindings = new List<ShortcutBinding>(shortcuts.Count);
        foreach (var shortcut in shortcuts)
        {
            var number = (uint)bindings.Count + 1;

            // While suspended the shortcut is only remembered; it is taken when the suspension ends.
            var isBound = MacKeyCodes.Find(shortcut.PreferredGesture.Key) is not null
                && (_suspensions > 0 || Take(number, shortcut.PreferredGesture));
            if (isBound)
            {
                _bound[number] = shortcut;
            }

            bindings.Add(new ShortcutBinding(shortcut.Id, isBound ? shortcut.PreferredGesture : null));
        }

        return Task.FromResult<IReadOnlyList<ShortcutBinding>>(bindings);
    }

    /// <summary>
    /// A combination Meerkat holds never reaches a window, so it has to be given back before the user can
    /// press it into a field.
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
        Release();
        _bound.Clear();
        if (_handler != 0)
        {
            _ = RemoveEventHandler(_handler);
            _handler = 0;
        }

        if (s_current == this)
        {
            s_current = null;
        }
    }

    /// <summary>The modifiers of Carbon for those of a gesture; the Windows key is the Command key of a Mac.</summary>
    internal static uint ToCarbon(ShortcutModifiers modifiers) =>
        (modifiers.HasFlag(ShortcutModifiers.Control) ? ControlKey : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Alt) ? OptionKey : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Shift) ? ShiftKey : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Meta) ? CommandKey : 0);

    private unsafe void InstallHandler()
    {
        if (_handler != 0)
        {
            return;
        }

        s_current = this;
        var type = new EventTypeSpec { EventClass = KeyboardClass, EventKind = HotKeyPressed };
        _ = InstallEventHandler(GetEventDispatcherTarget(), &OnHotKey, 1, ref type, 0, out _handler);
    }

    private bool Take(uint number, ShortcutGesture gesture)
    {
        if (MacKeyCodes.Find(gesture.Key) is not { } code)
        {
            return false;
        }

        var id = new EventHotKeyId { Signature = Signature, Id = number };
        if (RegisterEventHotKey(code, ToCarbon(gesture.Modifiers), id, GetEventDispatcherTarget(), 0, out var reference) != 0)
        {
            return false;
        }

        _registered[number] = reference;
        return true;
    }

    private void Release()
    {
        foreach (var reference in _registered.Values)
        {
            _ = UnregisterEventHotKey(reference);
        }

        _registered.Clear();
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

    [UnmanagedCallersOnly]
    private static int OnHotKey(nint handlerCall, nint theEvent, nint userData)
    {
        try
        {
            if (s_current is { } shortcuts
                && GetEventParameter(theEvent, DirectObject, HotKeyIdType, 0, (nuint)Marshal.SizeOf<EventHotKeyId>(), 0, out var id) == 0
                && id.Signature == Signature
                && shortcuts._bound.TryGetValue(id.Id, out var shortcut))
            {
                shortcuts.Activated?.Invoke(shortcuts, new ShortcutActivatedEventArgs(shortcut.Id));
                return 0;
            }
        }
        catch (Exception exception)
        {
            // Nothing may leave a function that Carbon called.
            Console.Error.WriteLine($"A global shortcut failed: {exception}");
        }

        return EventNotHandled;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHotKeyId
    {
        public uint Signature;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTypeSpec
    {
        public uint EventClass;
        public uint EventKind;
    }

    [DllImport(Carbon)]
    private static extern nint GetEventDispatcherTarget();

    [DllImport(Carbon)]
    private static extern unsafe int InstallEventHandler(
        nint target,
        delegate* unmanaged<nint, nint, nint, int> handler,
        nuint numberOfTypes,
        ref EventTypeSpec types,
        nint userData,
        out nint handlerReference);

    [DllImport(Carbon)]
    private static extern int RemoveEventHandler(nint handlerReference);

    [DllImport(Carbon)]
    private static extern int RegisterEventHotKey(uint keyCode, uint modifiers, EventHotKeyId id, nint target, uint options, out nint reference);

    [DllImport(Carbon)]
    private static extern int UnregisterEventHotKey(nint reference);

    [DllImport(Carbon)]
    private static extern int GetEventParameter(
        nint theEvent,
        uint name,
        uint desiredType,
        nint actualType,
        nuint bufferSize,
        nint actualSize,
        out EventHotKeyId data);

    private sealed class Suspension(CarbonGlobalShortcuts owner) : IDisposable
    {
        private CarbonGlobalShortcuts? _owner = owner;

        public void Dispose()
        {
            _owner?.Resume();
            _owner = null;
        }
    }
}
