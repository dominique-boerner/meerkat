using Avalonia.Threading;

namespace Meerkat.App.Animation;

/// <summary>
/// Runs a change over time on the UI thread. Starting anew replaces what was running, which lets one movement
/// take over from where another was interrupted.
/// </summary>
internal sealed class Tween
{
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(16);

    private DispatcherTimer? _timer;

    /// <param name="step">Told how much time has passed, from 0 to 1.</param>
    public void Start(TimeSpan duration, Action<double> step, Action? completed = null)
    {
        Stop();
        if (duration <= TimeSpan.Zero || !Motion.IsEnabled)
        {
            step(1);
            completed?.Invoke();
            return;
        }

        var started = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = FrameTime };
        timer.Tick += (_, _) =>
        {
            var progress = Math.Min(1, started.Elapsed / duration);
            step(progress);
            if (progress >= 1 && _timer == timer)
            {
                Stop();
                completed?.Invoke();
            }
        };
        _timer = timer;
        step(0);
        timer.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }
}
