using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Meerkat.Widgets.Notes.Storage;

/// <summary>
/// The trash of macOS, through the file manager of Foundation: what is deleted shows in the trash of the
/// Finder, which can put it back where it was.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class MacTrash
{
    private const string ObjCLibrary = "/usr/lib/libobjc.A.dylib";

    // Foundation is what NSFileManager and NSURL belong to; it has to be loaded before they can be found.
    private static readonly nint Foundation = NativeLibrary.Load("/System/Library/Frameworks/Foundation.framework/Foundation");

    /// <summary>Moves the file or the folder into the trash.</summary>
    /// <exception cref="IOException">It could not be moved.</exception>
    public static void Move(string path)
    {
        GC.KeepAlive(Foundation);
        var pool = objc_autoreleasePoolPush();
        var text = Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(path));
        try
        {
            var nsPath = Send(objc_getClass("NSString"), "stringWithUTF8String:", text);
            var url = Send(objc_getClass("NSURL"), "fileURLWithPath:", nsPath);
            var manager = Send(objc_getClass("NSFileManager"), "defaultManager");
            if (SendTrash(manager, sel_registerName("trashItemAtURL:resultingItemURL:error:"), url, 0, out var error) == 0)
            {
                var description = Marshal.PtrToStringUTF8(Send(Send(error, "localizedDescription"), "UTF8String"));
                throw new IOException($"'{path}' could not be moved to the trash: {description}");
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
            objc_autoreleasePoolPop(pool);
        }
    }

    private static nint Send(nint receiver, string selector) =>
        receiver == 0 ? 0 : objc_msgSend(receiver, sel_registerName(selector));

    private static nint Send(nint receiver, string selector, nint argument) =>
        receiver == 0 ? 0 : objc_msgSend(receiver, sel_registerName(selector), argument);

    [DllImport(ObjCLibrary, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint objc_getClass(string name);

    [DllImport(ObjCLibrary, CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint sel_registerName(string name);

    [DllImport(ObjCLibrary)]
    private static extern nint objc_msgSend(nint receiver, nint selector);

    [DllImport(ObjCLibrary)]
    private static extern nint objc_msgSend(nint receiver, nint selector, nint argument);

    [DllImport(ObjCLibrary, EntryPoint = "objc_msgSend")]
    private static extern byte SendTrash(nint receiver, nint selector, nint url, nint resultingUrl, out nint error);

    [DllImport(ObjCLibrary)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(ObjCLibrary)]
    private static extern void objc_autoreleasePoolPop(nint pool);
}
