using System.Runtime.InteropServices;
using Meerkat.Platform.MacOS.Native;

namespace Meerkat.Platform.MacOS;

/// <summary>
/// The icon of Meerkat in the menu bar, as a status item of AppKit. The icon of the toolkit cannot do
/// this: once it has a menu, it shows the menu on every click. Here a left click is the icon's own, and the
/// menu comes with a right click or with the Control key held, as with the icons of macOS itself.
/// </summary>
internal sealed class MacMenuBarIcon : IMenuBarIcon
{
    private const string ObjCLibrary = "/usr/lib/libobjc.A.dylib";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const nuint SourceAtop = 5;
    private const string TargetClassName = "MeerkatMenuBarTarget";
    private const double VariableLength = -1;
    private const double IconPoints = 18;
    private const long LeftMouseUpMask = 1 << 2;
    private const long RightMouseUpMask = 1 << 4;
    private const long RightMouseUp = 4;
    private const long ControlKeyFlag = 1 << 18;

    // AppKit calls plain functions; they find the icon here. There is one per process.
    private static MacMenuBarIcon? s_current;

    private IReadOnlyList<MenuBarEntry> _entries = [];
    private nint _statusItem;
    private nint _target;
    private nint _normalIcon;
    private nint _errorIcon;

    public event EventHandler? Clicked;

    public PixelRectangle? Bounds
    {
        get
        {
            var window = ObjC.Get(Button, "window");
            if (window == 0)
            {
                return null;
            }

            // AppKit counts from the bottom of the primary screen, the toolkit from its top.
            var frame = ObjC.GetRect(window, "frame");
            var screens = ObjC.Get(ObjC.Class("NSScreen"), "screens");
            var primary = ObjC.objc_msgSend_nint(screens, ObjC.Selector("objectAtIndex:"), 0);
            var top = ObjC.GetRect(primary, "frame").Height - frame.Y - frame.Height;
            return new PixelRectangle((int)Math.Round(frame.X), (int)Math.Round(top), (int)Math.Round(frame.Width), (int)Math.Round(frame.Height));
        }
    }

    private nint Button => ObjC.Get(_statusItem, "button");

    public unsafe void Show()
    {
        if (_statusItem != 0)
        {
            return;
        }

        s_current = this;
        _target = ObjC.objc_msgSend(ObjC.Get(TargetClass(), "alloc"), ObjC.Selector("init"));

        // The status bar keeps no reference of its own to the item.
        var statusBar = ObjC.Get(ObjC.Class("NSStatusBar"), "systemStatusBar");
        _statusItem = objc_msgSend_double(statusBar, ObjC.Selector("statusItemWithLength:"), VariableLength);
        ObjC.objc_msgSend(_statusItem, ObjC.Selector("retain"));

        _normalIcon = LoadIcon();
        _errorIcon = Tint(_normalIcon, ObjC.Get(ObjC.Class("NSColor"), "systemRedColor"));
        var button = Button;
        ObjC.Set(button, "setImage:", _normalIcon);
        ObjC.Set(button, "setTarget:", _target);
        ObjC.Set(button, "setAction:", ObjC.Selector("clicked:"));
        _ = objc_msgSend_long_long(button, ObjC.Selector("sendActionOn:"), LeftMouseUpMask | RightMouseUpMask);
        SetState(MenuBarIconState.Normal, "Meerkat");
    }

    public void SetState(MenuBarIconState state, string toolTip)
    {
        var button = Button;
        if (button == 0)
        {
            return;
        }

        // The usual icon is a template, which macOS gives the colour of the menu bar; the red one keeps its own.
        // Paused, it is dimmed as the icons of macOS are that have nothing to offer right now.
        ObjC.Set(button, "setImage:", state == MenuBarIconState.Error ? _errorIcon : _normalIcon);
        ObjC.Set(button, "setAppearsDisabled:", state == MenuBarIconState.Paused);
        ObjC.Set(button, "setToolTip:", ObjC.ToNSString(toolTip));
    }

    public void SetMenu(IReadOnlyList<MenuBarEntry> entries) => _entries = entries;

    public void Dispose()
    {
        if (_statusItem != 0)
        {
            var statusBar = ObjC.Get(ObjC.Class("NSStatusBar"), "systemStatusBar");
            ObjC.Set(statusBar, "removeStatusItem:", _statusItem);
            ObjC.objc_msgSend(_statusItem, ObjC.Selector("release"));
            _statusItem = 0;
        }

        foreach (var icon in (nint[])[_normalIcon, _errorIcon])
        {
            if (icon != 0)
            {
                ObjC.objc_msgSend(icon, ObjC.Selector("release"));
            }
        }

        _normalIcon = 0;
        _errorIcon = 0;

        if (_target != 0)
        {
            ObjC.objc_msgSend(_target, ObjC.Selector("release"));
            _target = 0;
        }

        if (s_current == this)
        {
            s_current = null;
        }
    }

    private static nint LoadIcon()
    {
        using var stream = typeof(MacMenuBarIcon).Assembly.GetManifestResourceStream("MenuBarIcon.png")
            ?? throw new InvalidOperationException("The icon of the menu bar is missing from the assembly.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var buffer = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            var data = objc_msgSend_bytes(ObjC.Class("NSData"), ObjC.Selector("dataWithBytes:length:"), buffer, (nuint)bytes.Length);
            var image = ObjC.objc_msgSend_nint(ObjC.Get(ObjC.Class("NSImage"), "alloc"), ObjC.Selector("initWithData:"), data);
            objc_msgSend_size(image, ObjC.Selector("setSize:"), new CGPoint { X = IconPoints, Y = IconPoints });
            ObjC.Set(image, "setTemplate:", true);
            return image;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>A copy of the icon in one colour, which is not a template, so that the menu bar keeps it.</summary>
    private static nint Tint(nint icon, nint colour)
    {
        var tinted = ObjC.objc_msgSend(icon, ObjC.Selector("copy"));
        ObjC.Set(tinted, "setTemplate:", false);
        ObjC.objc_msgSend(tinted, ObjC.Selector("lockFocus"));
        ObjC.objc_msgSend(colour, ObjC.Selector("set"));
        NSRectFillUsingOperation(new CGRect { Width = IconPoints, Height = IconPoints }, SourceAtop);
        ObjC.objc_msgSend(tinted, ObjC.Selector("unlockFocus"));
        return tinted;
    }

    /// <summary>The class AppKit sends the clicks to, made once at run time.</summary>
    private static unsafe nint TargetClass()
    {
        var existing = ObjC.Class(TargetClassName);
        if (existing != 0)
        {
            return existing;
        }

        var targetClass = objc_allocateClassPair(ObjC.Class("NSObject"), TargetClassName, 0);
        delegate* unmanaged<nint, nint, nint, void> clicked = &OnClicked;
        delegate* unmanaged<nint, nint, nint, void> chosen = &OnEntryChosen;
        class_addMethod(targetClass, ObjC.Selector("clicked:"), (nint)clicked, "v@:@");
        class_addMethod(targetClass, ObjC.Selector("entryChosen:"), (nint)chosen, "v@:@");
        objc_registerClassPair(targetClass);
        return targetClass;
    }

    [UnmanagedCallersOnly]
    private static void OnClicked(nint self, nint selector, nint sender)
    {
        try
        {
            if (s_current is not { } icon)
            {
                return;
            }

            var currentEvent = ObjC.Get(ObjC.Get(ObjC.Class("NSApplication"), "sharedApplication"), "currentEvent");
            var isSecondary = ObjC.GetLong(currentEvent, "type") == RightMouseUp
                || (ObjC.GetLong(currentEvent, "modifierFlags") & ControlKeyFlag) != 0;
            if (isSecondary)
            {
                icon.ShowMenu();
            }
            else
            {
                icon.Clicked?.Invoke(icon, EventArgs.Empty);
            }
        }
        catch (Exception exception)
        {
            // Nothing may leave a function that AppKit called.
            Console.Error.WriteLine($"The icon in the menu bar failed: {exception}");
        }
    }

    [UnmanagedCallersOnly]
    private static void OnEntryChosen(nint self, nint selector, nint sender)
    {
        try
        {
            var index = (int)ObjC.GetLong(sender, "tag");
            if (s_current is { } icon && index >= 0 && index < icon._entries.Count)
            {
                icon._entries[index].Run?.Invoke();
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"An entry of the menu in the menu bar failed: {exception}");
        }
    }

    /// <summary>The character AppKit shows a key as beside a menu entry; null for a key it has none for.</summary>
    internal static string? KeyEquivalent(string key) => key switch
    {
        { Length: 1 } when char.IsAsciiLetterOrDigit(key[0]) => key.ToLowerInvariant(),
        "Return" => "\r",
        "Tab" => "\t",
        "Space" => " ",
        "Escape" => "\u001B",
        "Back" => "\u0008",
        "Delete" => "\u007F",
        "Up" => FunctionKey(0xF700),
        "Down" => FunctionKey(0xF701),
        "Left" => FunctionKey(0xF702),
        "Right" => FunctionKey(0xF703),
        "Home" => FunctionKey(0xF729),
        "End" => FunctionKey(0xF72B),
        "PageUp" => FunctionKey(0xF72C),
        "Next" => FunctionKey(0xF72D),
        "OemComma" => ",",
        "OemPeriod" => ".",
        "OemMinus" => "-",
        "OemPlus" => "=",
        "OemQuestion" => "/",
        _ when key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out var number) && number is >= 1 and <= 20 =>
            FunctionKey(0xF704 + number - 1),
        _ => null,
    };

    // The keys without a character of their own have one in a range AppKit keeps for them.
    private static string FunctionKey(int code) => ((char)code).ToString();

    internal static long ModifierMask(ShortcutModifiers modifiers) =>
        (modifiers.HasFlag(ShortcutModifiers.Shift) ? 1L << 17 : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Control) ? 1L << 18 : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Alt) ? 1L << 19 : 0)
        | (modifiers.HasFlag(ShortcutModifiers.Meta) ? 1L << 20 : 0);

    // The menu belongs to the item only while it is shown, so that a left click stays the icon's own.
    private void ShowMenu()
    {
        var menu = ObjC.objc_msgSend_nint(ObjC.Get(ObjC.Class("NSMenu"), "alloc"), ObjC.Selector("initWithTitle:"), ObjC.ToNSString(string.Empty));
        ObjC.Set(menu, "setAutoenablesItems:", false);
        for (var index = 0; index < _entries.Count; index++)
        {
            var entry = _entries[index];
            nint item;
            if (entry.IsSeparator)
            {
                item = ObjC.Get(ObjC.Class("NSMenuItem"), "separatorItem");
            }
            else
            {
                item = ObjC.objc_msgSend_nint_nint_nint(
                    ObjC.Get(ObjC.Class("NSMenuItem"), "alloc"),
                    ObjC.Selector("initWithTitle:action:keyEquivalent:"),
                    ObjC.ToNSString(entry.Title),
                    entry.Run is null ? 0 : ObjC.Selector("entryChosen:"),
                    ObjC.ToNSString(string.Empty));
                ObjC.Set(item, "setTarget:", _target);
                ObjC.Set(item, "setTag:", (long)index);
                ObjC.Set(item, "setEnabled:", entry.IsEnabled && entry.Run is not null);
                if (entry.Shortcut is { } shortcut && KeyEquivalent(shortcut.Key) is { } key)
                {
                    // Only shown: the menu is open for a moment, the shortcut itself is held by the system.
                    ObjC.Set(item, "setKeyEquivalent:", ObjC.ToNSString(key));
                    ObjC.Set(item, "setKeyEquivalentModifierMask:", ModifierMask(shortcut.Modifiers));
                }

                ObjC.objc_msgSend(item, ObjC.Selector("autorelease"));
            }

            ObjC.Set(menu, "addItem:", item);
        }

        // Shown by AppKit as the menu of the item, which waits until the menu is closed.
        ObjC.Set(_statusItem, "setMenu:", menu);
        ObjC.objc_msgSend_void_nint(Button, ObjC.Selector("performClick:"), 0);
        ObjC.Set(_statusItem, "setMenu:", (nint)0);
        ObjC.objc_msgSend(menu, ObjC.Selector("release"));
    }

    [DllImport(ObjCLibrary, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint objc_allocateClassPair(nint superclass, string name, nint extraBytes);

    [DllImport(ObjCLibrary)]
    private static extern void objc_registerClassPair(nint targetClass);

    [DllImport(ObjCLibrary, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool class_addMethod(nint targetClass, nint selector, nint implementation, string types);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern nint objc_msgSend_double(nint receiver, nint selector, double argument);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern nint objc_msgSend_bytes(nint receiver, nint selector, nint bytes, nuint length);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern long objc_msgSend_long_long(nint receiver, nint selector, long argument);

    [DllImport(AppKit)]
    private static extern void NSRectFillUsingOperation(CGRect rectangle, nuint operation);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern void objc_msgSend_size(nint receiver, nint selector, CGPoint size);
}
