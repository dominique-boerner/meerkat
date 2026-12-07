using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS.Native;

/// <summary>
/// Calls back on the main thread, at an interval, while the run loop of AppKit runs: in every mode, so also
/// while a menu is open or the pointer drags something.
/// </summary>
internal sealed class MainLoopTimer : IDisposable
{
    private readonly Action _tick;
    private GCHandle _self;
    private nint _timer;

    public unsafe MainLoopTimer(TimeSpan interval, Action tick)
    {
        _tick = tick;
        _self = GCHandle.Alloc(this);
        var context = new TimerContext { Info = GCHandle.ToIntPtr(_self) };
        _timer = CFRunLoopTimerCreate(
            0,
            CoreFoundation.CFAbsoluteTimeGetCurrent() + interval.TotalSeconds,
            interval.TotalSeconds,
            0,
            0,
            &OnTick,
            ref context);
        CoreFoundation.CFRunLoopAddTimer(CoreFoundation.CFRunLoopGetMain(), _timer, CommonModes);
    }

    private static nint CommonModes { get; } = CoreFoundation.Constant(
        NativeLibrary.Load(CoreFoundation.Library),
        "kCFRunLoopCommonModes");

    public void Dispose()
    {
        if (_timer != 0)
        {
            CoreFoundation.CFRunLoopTimerInvalidate(_timer);
            CoreFoundation.Release(_timer);
            _timer = 0;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    [UnmanagedCallersOnly]
    private static void OnTick(nint timer, nint info)
    {
        try
        {
            if (GCHandle.FromIntPtr(info).Target is MainLoopTimer self)
            {
                self._tick();
            }
        }
        catch (Exception exception)
        {
            // Nothing may leave a function that Core Foundation called.
            Console.Error.WriteLine($"A timer of the main loop failed: {exception}");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TimerContext
    {
        public nint Version;
        public nint Info;
        public nint Retain;
        public nint Release;
        public nint CopyDescription;
    }

    [DllImport(CoreFoundation.Library)]
    private static extern unsafe nint CFRunLoopTimerCreate(
        nint allocator,
        double fireDate,
        double interval,
        nuint flags,
        nint order,
        delegate* unmanaged<nint, nint, void> callout,
        ref TimerContext context);
}
