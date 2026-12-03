using System.Windows.Input;

namespace Meerkat.Widgets.Server.ViewModels;

/// <summary>One entry of the context menu of a machine.</summary>
public sealed record HostMenuEntry(string Title, ICommand Command, bool IsEnabled = true);

/// <summary>How something the user started for a machine is going, shown with the machine.</summary>
/// <param name="HostId">The machine it belongs to.</param>
/// <param name="Key">What was started; a newer notice of the same thing replaces the older one.</param>
public sealed record HostNotice(string HostId, string Key, string Text, DateTimeOffset At)
{
    /// <summary>Tells apart two notices that read the same.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    public bool IsFailure { get; init; }

    /// <summary>Not over yet; such a notice stays until it is.</summary>
    public bool IsRunning { get; init; }

    /// <summary>More than fits into one line, such as what a program printed.</summary>
    public string? Details { get; init; }

    /// <summary>For what failed while the user may be elsewhere: the title of a card in the status bar.</summary>
    public string? AlertTitle { get; init; }

    public bool HasDetails => !string.IsNullOrEmpty(Details);

    public bool CanDismiss => !IsRunning;
}
