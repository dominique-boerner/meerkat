using System.Runtime.InteropServices;
using System.Text;

namespace Meerkat.Platform.MacOS.Native;

/// <summary>The few functions of Core Foundation that the other frameworks are asked with.</summary>
internal static class CoreFoundation
{
    public const string Library = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    private const uint Utf8Encoding = 0x08000100;

    private static readonly nint Handle = NativeLibrary.Load(Library);

    public static nint True { get; } = Constant(Handle, "kCFBooleanTrue");

    /// <summary>What a dictionary of objects needs to retain and release its keys and values.</summary>
    public static nint KeyCallBacks { get; } = NativeLibrary.GetExport(Handle, "kCFTypeDictionaryKeyCallBacks");

    public static nint ValueCallBacks { get; } = NativeLibrary.GetExport(Handle, "kCFTypeDictionaryValueCallBacks");

    /// <summary>The value of a constant a framework exports, such as kSecClass: a pointer to the object.</summary>
    public static nint Constant(nint library, string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(library, name));

    /// <summary>A new string, to be released by the caller.</summary>
    public static nint CreateString(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return CFStringCreateWithBytes(0, bytes, bytes.Length, Utf8Encoding, 0);
    }

    /// <summary>New data holding these bytes, to be released by the caller.</summary>
    public static nint CreateData(byte[] bytes) => CFDataCreate(0, bytes, bytes.Length);

    public static byte[] ReadData(nint data)
    {
        var length = (int)CFDataGetLength(data);
        var bytes = new byte[length];
        if (length > 0)
        {
            Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, length);
        }

        return bytes;
    }

    /// <summary>The text of a CFString or NSString; null for none.</summary>
    public static string? ReadString(nint text)
    {
        if (text == 0)
        {
            return null;
        }

        var length = CFStringGetLength(text);
        var size = CFStringGetMaximumSizeForEncoding(length, Utf8Encoding) + 1;
        var buffer = new byte[size];
        return CFStringGetCString(text, buffer, size, Utf8Encoding) != 0
            ? Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0) is var end and >= 0 ? end : buffer.Length)
            : null;
    }

    /// <summary>A new dictionary of these pairs, to be released by the caller.</summary>
    public static nint CreateDictionary(IReadOnlyList<(nint Key, nint Value)> pairs)
    {
        var keys = pairs.Select(pair => pair.Key).ToArray();
        var values = pairs.Select(pair => pair.Value).ToArray();
        return CFDictionaryCreate(0, keys, values, keys.Length, KeyCallBacks, ValueCallBacks);
    }

    public static void Release(nint value)
    {
        if (value != 0)
        {
            CFRelease(value);
        }
    }

    [DllImport(Library)]
    public static extern void CFRelease(nint value);

    [DllImport(Library)]
    public static extern nint CFArrayGetCount(nint array);

    [DllImport(Library)]
    public static extern nint CFArrayGetValueAtIndex(nint array, nint index);

    [DllImport(Library)]
    public static extern nint CFDictionaryGetValue(nint dictionary, nint key);

    [DllImport(Library)]
    public static extern nint CFRunLoopGetMain();

    [DllImport(Library)]
    public static extern void CFRunLoopAddTimer(nint runLoop, nint timer, nint mode);


    [DllImport(Library)]
    public static extern void CFRunLoopTimerInvalidate(nint timer);

    [DllImport(Library)]
    public static extern double CFAbsoluteTimeGetCurrent();

    [DllImport(Library)]
    private static extern nint CFStringCreateWithBytes(nint allocator, byte[] bytes, nint length, uint encoding, byte isExternalRepresentation);

    [DllImport(Library)]
    private static extern nint CFStringGetLength(nint text);

    [DllImport(Library)]
    private static extern nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);

    [DllImport(Library)]
    private static extern byte CFStringGetCString(nint text, byte[] buffer, nint size, uint encoding);

    [DllImport(Library)]
    private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);

    [DllImport(Library)]
    private static extern nint CFDataGetLength(nint data);

    [DllImport(Library)]
    private static extern nint CFDataGetBytePtr(nint data);

    [DllImport(Library)]
    private static extern nint CFDictionaryCreate(nint allocator, nint[] keys, nint[] values, nint count, nint keyCallBacks, nint valueCallBacks);
}
