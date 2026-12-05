namespace Meerkat.Platform.Windows.Tests;

/// <summary>Meerkat is left out of what others see of the screen, without touching windows nobody sees.</summary>
public sealed class CaptureExclusionTests
{
    private static readonly IntPtr StatusBar = new(1);
    private static readonly IntPtr Panel = new(2);
    private static readonly IntPtr HiddenOwner = new(3);

    private readonly FakeCaptureWindows _windows = new();

    [Fact]
    public void SwitchedOn_TheWindowsThatAreShownAreLeftOut()
    {
        _windows.Show(StatusBar);
        _windows.Add(HiddenOwner);
        using var exclusion = new CaptureExclusion(_windows);

        exclusion.SetEnabled(true);

        Assert.True(exclusion.IsEnabled);
        Assert.True(_windows.IsExcluded(StatusBar));
        Assert.Equal([(StatusBar, true)], _windows.Changes);
    }

    [Fact]
    public void AWindowNobodySees_IsNeverTouched()
    {
        // Windows draws such a window on the screen, empty, once it was left out of captures and taken in again.
        _windows.Show(StatusBar);
        _windows.Add(HiddenOwner);
        using var exclusion = new CaptureExclusion(_windows);

        exclusion.SetEnabled(true);
        exclusion.SetEnabled(false);
        exclusion.SetEnabled(true);
        exclusion.SetEnabled(false);

        Assert.DoesNotContain(_windows.Changes, change => change.Window == HiddenOwner);
        Assert.False(_windows.IsExcluded(StatusBar));
    }

    [Fact]
    public void AWindowShownLater_IsLeftOutThen()
    {
        _windows.Add(Panel);
        using var exclusion = new CaptureExclusion(_windows);
        exclusion.SetEnabled(true);
        Assert.False(_windows.IsExcluded(Panel));

        _windows.Show(Panel);

        Assert.True(_windows.IsExcluded(Panel));
    }

    [Fact]
    public void AWindowHiddenWhileSwitchingOff_IsPutRightWhenItIsShownAgain()
    {
        _windows.Show(Panel);
        using var exclusion = new CaptureExclusion(_windows);
        exclusion.SetEnabled(true);
        _windows.Hide(Panel);

        exclusion.SetEnabled(false);

        // Left as it was while nobody sees it, and visible to captures again as soon as it is shown.
        Assert.True(_windows.IsExcluded(Panel));
        _windows.Show(Panel);
        Assert.False(_windows.IsExcluded(Panel));
    }

    [Fact]
    public void WhatIsRightAlready_IsNotSetAgain()
    {
        _windows.Show(StatusBar);
        using var exclusion = new CaptureExclusion(_windows);
        exclusion.SetEnabled(true);
        exclusion.SetEnabled(true);
        _windows.Hide(StatusBar);
        _windows.Show(StatusBar);

        Assert.Single(_windows.Changes);
    }

    [Fact]
    public void NeverSwitchedOn_NothingIsWatchedOrTouched()
    {
        _windows.Show(StatusBar);
        using var exclusion = new CaptureExclusion(_windows);

        exclusion.SetEnabled(false);
        _windows.Show(Panel);

        Assert.Equal(0, _windows.Watches);
        Assert.Empty(_windows.Changes);
    }

    [Fact]
    public void OnAWindowsThatCannotLeaveWindowsOut_ItStaysOff()
    {
        _windows.CanExclude = false;
        _windows.Show(StatusBar);
        using var exclusion = new CaptureExclusion(_windows);

        exclusion.SetEnabled(true);

        Assert.False(exclusion.IsEnabled);
        Assert.Empty(_windows.Changes);
    }

    [Fact]
    public void Disposed_NoWindowIsWatchedAnyLonger()
    {
        var exclusion = new CaptureExclusion(_windows);
        exclusion.SetEnabled(true);
        Assert.Equal(1, _windows.Watches);

        exclusion.Dispose();
        _windows.Show(Panel);

        Assert.Equal(0, _windows.Watches);
        Assert.False(_windows.IsExcluded(Panel));
    }

    private sealed class FakeCaptureWindows : ICaptureWindows
    {
        private readonly List<IntPtr> _all = [];
        private readonly HashSet<IntPtr> _visible = [];
        private readonly HashSet<IntPtr> _excluded = [];
        private readonly List<Action<IntPtr>> _watchers = [];

        public bool CanExclude { get; set; } = true;

        public List<(IntPtr Window, bool Excluded)> Changes { get; } = [];

        public int Watches => _watchers.Count;

        public void Add(IntPtr window) => _all.Add(window);

        public void Show(IntPtr window)
        {
            if (!_all.Contains(window))
            {
                _all.Add(window);
            }

            _visible.Add(window);
            foreach (var watcher in _watchers.ToArray())
            {
                watcher(window);
            }
        }

        public void Hide(IntPtr window) => _visible.Remove(window);

        public IReadOnlyList<IntPtr> GetVisibleWindows() => [.. _all.Where(_visible.Contains)];

        public bool IsExcluded(IntPtr window) => _excluded.Contains(window);

        public void SetExcluded(IntPtr window, bool excluded)
        {
            Changes.Add((window, excluded));
            if (excluded)
            {
                _excluded.Add(window);
            }
            else
            {
                _excluded.Remove(window);
            }
        }

        public IDisposable WatchShown(Action<IntPtr> onShown)
        {
            _watchers.Add(onShown);
            return new Watch(() => _watchers.Remove(onShown));
        }

        private sealed class Watch(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }
}
