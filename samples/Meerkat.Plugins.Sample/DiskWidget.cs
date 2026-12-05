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
    // Plain text for now: DiskView.xaml next to this file is the view of WPF and is ported with the theme.
    private TextBlock? _view;
    private string _text = string.Empty;
    private DateTimeOffset? _lowSince;

    public event EventHandler? StatusChanged;

    public string Id => "sample-disk";

    public string Title => "Disk";

    public string Icon => "\uEDA2";

    public Control View => _view ??= new TextBlock { Text = _text };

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
        _text = $"{freeGigabytes:0.0} GB free of {drive.TotalSize / 1e9:0} GB";
        if (_view is not null)
        {
            _view.Text = _text;
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
