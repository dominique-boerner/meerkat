using System.Runtime.InteropServices;

namespace Meerkat.Platform.MacOS.Native;

/// <summary>
/// Calls back on the main thread, at an interval, while the run loop of AppKit runs: in every mode, so also
/// while a menu is open or the pointer drags something.
/// </summary>
internal sealed class MainLoopTimer : IDisposable
{
    // How much of its interval a call may come late, so that the system can wake up for several timers at
    // once. Apple asks at least a tenth of every timer that repeats.
    private const double Tolerance = 0.1;

    private readonly Action _tick;
    private GCHandle _self;
    private TimeSpan _interval;
    private nint _timer;

    public MainLoopTimer(TimeSpan interval, Action tick)
    {
        _tick = tick;
        _interval = interval;
        _self = GCHandle.Alloc(this);
        Start();
    }

    /// <summary>The time between two calls. Another one counts from now on; a call may set it.</summary>
    public TimeSpan Interval
    {
        get => _interval;
        set
        {
            if (value == _interval || _timer == 0)
            {
                return;
            }

            // A timer of Core Foundation keeps the interval it was made with, so another takes its place.
            _interval = value;
            Stop();
            Start();
        }
    }

    private static nint CommonModes { get; } = CoreFoundation.Constant(
        NativeLibrary.Load(CoreFoundation.Library),
        "kCFRunLoopCommonModes");

    public void Dispose()
    {
        Stop();
        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    private unsafe void Start()
    {
        var seconds = _interval.TotalSeconds;
        var context = new TimerContext { Info = GCHandle.ToIntPtr(_self) };
        _timer = CFRunLoopTimerCreate(
            0,
            CoreFoundation.CFAbsoluteTimeGetCurrent() + seconds,
            seconds,
            0,
            0,
            &OnTick,
            ref context);
        CFRunLoopTimerSetTolerance(_timer, seconds * Tolerance);
        CoreFoundation.CFRunLoopAddTimer(CoreFoundation.CFRunLoopGetMain(), _timer, CommonModes);
    }

    private void Stop()
    {
        if (_timer != 0)
        {
            CoreFoundation.CFRunLoopTimerInvalidate(_timer);
            CoreFoundation.Release(_timer);
            _timer = 0;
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

    [DllImport(CoreFoundation.Library)]
    private static extern void CFRunLoopTimerSetTolerance(nint timer, double tolerance);
}
