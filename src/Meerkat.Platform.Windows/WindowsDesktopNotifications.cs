using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows;

/// <summary>
/// Windows shows a message on behalf of an icon in the notification area, and presents it as it presents
/// the messages of any other program. The icon of Meerkat belongs to the user interface, so a second one
/// stands there for as long as a message does.
/// </summary>
internal sealed class WindowsDesktopNotifications : IDesktopNotifications, IDisposable
{
    /// <summary>What the icon tells the window about: a message went away, or the user clicked it.</summary>
    internal const uint CallbackMessage = 0x8000 + 1; // WM_APP + 1

    internal const int BalloonHidden = 0x0403;
    internal const int BalloonTimedOut = 0x0404;
    internal const int BalloonClicked = 0x0405;

    // The most characters Windows takes, without the zero that ends a text.
    internal const int TitleLength = 63;
    internal const int MessageLength = 255;

    private const uint IconId = 1;

    private const uint NimAdd = 0;
    private const uint NimModify = 1;
    private const uint NimDelete = 2;
    private const uint NimSetVersion = 4;

    private const uint NifMessage = 0x01;
    private const uint NifIcon = 0x02;
    private const uint NifTip = 0x04;
    private const uint NifInfo = 0x10;
    private const uint NifShowTip = 0x80;

    private const uint NiifUser = 0x04;
    private const uint NiifLargeIcon = 0x20;

    // Not in the first hour after an installation of Windows and not while the user asked for quiet.
    private const uint NiifRespectQuietTime = 0x80;

    private const uint NotifyIconVersion4 = 4;
    private const uint WmTimer = 0x0113;
    private const nint DefaultApplicationIcon = 32512;

    // Windows does not tell of a message it never showed, as with notifications switched off.
    private const uint LongestStay = 60_000;

    private MessageWindow? _window;
    private IntPtr _largeIcon;
    private IntPtr _smallIcon;
    private bool _isDisposed;

    public bool IsSupported => true;

    /// <summary>Whether the second icon stands in the notification area.</summary>
    internal bool IsIconShown { get; private set; }

    /// <summary>The window the icon tells its news to.</summary>
    internal IntPtr WindowHandle => (_window ??= new MessageWindow(OnMessage)).Handle;

    public Task ShowAsync(string title, string message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled(cancellationToken);
        }

        try
        {
            Show(title, message);
            return Task.CompletedTask;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Task.FromException(exception);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        RemoveIcon();
        _window?.Dispose();
        _window = null;
        if (_largeIcon != IntPtr.Zero)
        {
            DestroyIcon(_largeIcon);
        }

        if (_smallIcon != IntPtr.Zero)
        {
            DestroyIcon(_smallIcon);
        }
    }

    /// <summary>Cuts a text to what Windows takes, marking that something is missing.</summary>
    internal static string Fit(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        // A character of two halves is not torn apart.
        var end = length - 1;
        if (char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return string.Concat(text.AsSpan(0, end), "…");
    }

    /// <summary>What Windows is told, apart from the handles; for tests.</summary>
    internal static NotifyIconData Describe(string title, string message)
    {
        var data = CreateData();
        data.Flags = NifInfo;

        // Without a text Windows shows nothing at all, so a message that is only a title says it as its text.
        var hasMessage = message.Length > 0;
        data.InfoTitle = hasMessage ? Fit(title, TitleLength) : string.Empty;
        data.Info = Fit(hasMessage ? message : title, MessageLength);
        return data;
    }

    private static NotifyIconData CreateData() => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Id = IconId,
        Tip = string.Empty,
        Info = string.Empty,
        InfoTitle = string.Empty,
    };

    private void Show(string title, string message)
    {
        if (!IsIconShown)
        {
            AddIcon();
        }

        var data = Describe(title, message);
        data.Window = WindowHandle;
        data.InfoFlags = NiifRespectQuietTime;
        if (_largeIcon != IntPtr.Zero)
        {
            data.InfoFlags |= NiifUser | NiifLargeIcon;
            data.BalloonIcon = _largeIcon;
        }

        if (!ShellNotifyIcon(NimModify, ref data))
        {
            RemoveIcon();
            throw new InvalidOperationException("Windows did not take the notification.");
        }

        // Starts over with every message, so the latest one has its full time.
        SetTimer(WindowHandle, IconId, LongestStay, IntPtr.Zero);
    }

    private void AddIcon()
    {
        LoadIcons();
        var data = CreateData();
        data.Window = WindowHandle;
        data.Flags = NifMessage | NifIcon | NifTip | NifShowTip;
        data.CallbackMessage = CallbackMessage;
        data.Icon = _smallIcon != IntPtr.Zero ? _smallIcon : LoadIcon(IntPtr.Zero, DefaultApplicationIcon);
        data.Tip = "Meerkat notification";
        if (!ShellNotifyIcon(NimAdd, ref data))
        {
            throw new InvalidOperationException("Windows has no notification area that takes an icon.");
        }

        IsIconShown = true;
        data.Version = NotifyIconVersion4;
        ShellNotifyIcon(NimSetVersion, ref data);
    }

    private void RemoveIcon()
    {
        if (!IsIconShown)
        {
            return;
        }

        IsIconShown = false;
        KillTimer(WindowHandle, IconId);
        var data = CreateData();
        data.Window = WindowHandle;
        ShellNotifyIcon(NimDelete, ref data);
    }

    // The icon of the running program, which is the one of Meerkat.
    private void LoadIcons()
    {
        if (_smallIcon == IntPtr.Zero && Environment.ProcessPath is { } program)
        {
            ExtractIconEx(program, 0, out _largeIcon, out _smallIcon, 1);
        }
    }

    private void OnMessage(uint message, IntPtr wParam, IntPtr lParam)
    {
        // The event is in the lower half; the upper one names the icon.
        var isOver = message == CallbackMessage
            && (int)(lParam.ToInt64() & 0xFFFF) is BalloonHidden or BalloonTimedOut or BalloonClicked;
        if (isOver || message == WmTimer)
        {
            RemoveIcon();
        }
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellNotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("shell32.dll", EntryPoint = "ExtractIconExW", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, out IntPtr largeIcon, out IntPtr smallIcon, uint count);

    [DllImport("user32.dll", EntryPoint = "LoadIconW")]
    private static extern IntPtr LoadIcon(IntPtr instance, nint name);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern nuint SetTimer(IntPtr window, nuint id, uint milliseconds, IntPtr procedure);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool KillTimer(IntPtr window, nuint id);

    /// <summary>NOTIFYICONDATAW, as Windows has it since Vista.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;

        public uint State;
        public uint StateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MessageLength + 1)]
        public string Info;

        public uint Version;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = TitleLength + 1)]
        public string InfoTitle;

        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }
}
