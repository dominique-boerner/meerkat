using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS.Native;

/// <summary>A point or a size of AppKit and Core Graphics, in points.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CGPoint
{
    public double X;
    public double Y;
}

/// <summary>A rectangle of AppKit, in points, with its origin at the bottom left.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CGRect
{
    public double X;
    public double Y;
    public double Width;
    public double Height;
}

/// <summary>
/// Sends messages to objects of AppKit through the Objective-C runtime. Each overload of objc_msgSend is
/// the signature of the methods it is used for: on arm64 the arguments of a message travel as those of
/// a plain function, which these declarations are.
/// </summary>
internal static class ObjC
{
    private const string Library = "/usr/lib/libobjc.A.dylib";

    public static nint Class(string name) => objc_getClass(name);

    public static nint Selector(string name) => sel_registerName(name);

    /// <summary>A class method or a getter that answers an object.</summary>
    public static nint Get(nint receiver, string selector) =>
        receiver == 0 ? 0 : objc_msgSend(receiver, sel_registerName(selector));

    public static bool GetBool(nint receiver, string selector) =>
        receiver != 0 && objc_msgSend_bool(receiver, sel_registerName(selector)) != 0;

    public static double GetDouble(nint receiver, string selector) =>
        receiver == 0 ? 0 : objc_msgSend_double(receiver, sel_registerName(selector));

    public static long GetLong(nint receiver, string selector) =>
        receiver == 0 ? 0 : objc_msgSend_long(receiver, sel_registerName(selector));

    public static void Set(nint receiver, string selector, bool value)
    {
        if (receiver != 0)
        {
            objc_msgSend_void_bool(receiver, sel_registerName(selector), value ? (byte)1 : (byte)0);
        }
    }

    public static void Set(nint receiver, string selector, long value)
    {
        if (receiver != 0)
        {
            objc_msgSend_void_long(receiver, sel_registerName(selector), value);
        }
    }

    public static void Set(nint receiver, string selector, nint value)
    {
        if (receiver != 0)
        {
            objc_msgSend_void_nint(receiver, sel_registerName(selector), value);
        }
    }

    public static bool RespondsTo(nint receiver, string selector) =>
        receiver != 0 && objc_msgSend_bool_nint(receiver, sel_registerName("respondsToSelector:"), sel_registerName(selector)) != 0;

    /// <summary>The frame of a window or a screen, in points from the bottom left of the primary screen.</summary>
    public static CGRect GetRect(nint receiver, string selector)
    {
        if (receiver == 0)
        {
            return default;
        }

        // Larger than two registers: on Intel it comes back through memory the caller provides.
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            objc_msgSend_stret(out var rectangle, receiver, sel_registerName(selector));
            return rectangle;
        }

        return objc_msgSend_rect(receiver, sel_registerName(selector));
    }

    /// <summary>An NSString as text; null for nil.</summary>
    public static string? ToText(nint nsString)
    {
        if (nsString == 0)
        {
            return null;
        }

        var utf8 = objc_msgSend(nsString, sel_registerName("UTF8String"));
        return utf8 == 0 ? null : Marshal.PtrToStringUTF8(utf8);
    }

    /// <summary>A new NSString that the autorelease pool of the run loop owns.</summary>
    public static nint ToNSString(string text)
    {
        var utf8 = Marshal.StringToCoTaskMemUTF8(text);
        try
        {
            return objc_msgSend_nint(Class("NSString"), sel_registerName("stringWithUTF8String:"), utf8);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    [DllImport(Library, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint objc_getClass(string name);

    [DllImport(Library, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint sel_registerName(string name);

    [DllImport(Library)]
    public static extern nint objc_msgSend(nint receiver, nint selector);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern nint objc_msgSend_nint(nint receiver, nint selector, nint argument);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern nint objc_msgSend_nint_nint_nint(nint receiver, nint selector, nint first, nint second, nint third);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern byte objc_msgSend_bool(nint receiver, nint selector);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern byte objc_msgSend_bool_nint(nint receiver, nint selector, nint argument);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern byte objc_msgSend_bool_nint_nint_nint(nint receiver, nint selector, nint first, nint second, nint third);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern double objc_msgSend_double(nint receiver, nint selector);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern long objc_msgSend_long(nint receiver, nint selector);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern void objc_msgSend_void_bool(nint receiver, nint selector, byte argument);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern void objc_msgSend_void_long(nint receiver, nint selector, long argument);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    public static extern void objc_msgSend_void_nint(nint receiver, nint selector, nint argument);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    private static extern CGRect objc_msgSend_rect(nint receiver, nint selector);

    [DllImport(Library)]
    private static extern void objc_msgSend_stret(out CGRect result, nint receiver, nint selector);
}
