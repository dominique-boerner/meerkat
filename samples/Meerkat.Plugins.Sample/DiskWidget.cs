using Avalonia.Controls;
using Avalonia.Threading;
using Meerkat.Abstractions;

namespace Meerkat.Plugins.Sample;

/// <summary>
/// Watches the free space of the home directory. Meerkat finds the class because it is public and
/// implements <see cref="IOverlayWidget"/>, and hands the constructor the services it asks for.
/// </summary>
public sealed class DiskWidget(IOverlayState overlayState) : IOverlayWidget
{
    private const double WarningThresholdGigabytes = 20;

    private DispatcherTimer? _timer;
    private DiskView? _view;
    private (string Drive, double Free, double Total) _shown;
    private DateTimeOffset? _lowSince;

    public event EventHandler? StatusChanged;

    public string Id => "sample-disk";

    public string Title => "Disk";

    public string Icon => "\uEDA2";

    // Made when the panel first shows the page, which may be after the first reading.
    public Control View => _view ??= Show(new DiskView());

    public WidgetStatus? Status { get; private set; }

    public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _timer ??= new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, OnTick);
        _timer.Start();
        Refresh();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Stop();
        return Task.CompletedTask;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // Skip work nobody can see.
        if (overlayState.IsVisible)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var drive = new DriveInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var freeGigabytes = drive.AvailableFreeSpace / 1e9;
        var isLow = freeGigabytes < WarningThresholdGigabytes;
        _lowSince = isLow ? _lowSince ?? DateTimeOffset.Now : null;

        Status = new WidgetStatus("Disk", $"{freeGigabytes:0} GB", isLow ? WidgetSeverity.Warning : WidgetSeverity.Ok);
        Alerts = isLow
            ? [new WidgetAlert(WidgetSeverity.Warning, "The home directory is almost full", $"{freeGigabytes:0} GB free", _lowSince!.Value)]
            : [];
        _shown = (drive.Name, freeGigabytes, drive.TotalSize / 1e9);
        if (_view is not null)
        {
            Show(_view);
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private DiskView Show(DiskView view)
    {
        view.Show(_shown.Drive, _shown.Free, _shown.Total);
        return view;
    }
}
