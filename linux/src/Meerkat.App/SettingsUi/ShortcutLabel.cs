using Avalonia;
using Avalonia.Controls;

namespace Meerkat.App.SettingsUi;

/// <summary>
/// Says which keys the desktop has given a hotkey. What the settings of Meerkat hold is only what it asked
/// for, so the two are shown side by side.
/// </summary>
public sealed class ShortcutLabel : TextBlock
{
    public static readonly StyledProperty<string?> ShortcutIdProperty =
        AvaloniaProperty.Register<ShortcutLabel, string?>(nameof(ShortcutId));

    /// <summary>The keys by the id of the hotkey, in the words of the desktop; empty where it gave none.</summary>
    public static readonly StyledProperty<IReadOnlyDictionary<string, string>?> ShortcutsProperty =
        AvaloniaProperty.Register<ShortcutLabel, IReadOnlyDictionary<string, string>?>(nameof(Shortcuts));

    public string? ShortcutId
    {
        get => GetValue(ShortcutIdProperty);
        set => SetValue(ShortcutIdProperty, value);
    }

    public IReadOnlyDictionary<string, string>? Shortcuts
    {
        get => GetValue(ShortcutsProperty);
        set => SetValue(ShortcutsProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShortcutIdProperty || change.Property == ShortcutsProperty)
        {
            Text = ShortcutId is { } id && Shortcuts is { } shortcuts && shortcuts.TryGetValue(id, out var trigger)
                ? trigger.Length > 0 ? $"Desktop: {trigger}" : "Desktop: no keys"
                : string.Empty;
        }
    }
}
