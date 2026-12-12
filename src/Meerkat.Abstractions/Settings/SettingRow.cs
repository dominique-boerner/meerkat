using Avalonia;
using Avalonia.Controls;

namespace Meerkat.Abstractions.Settings;

/// <summary>
/// One setting as a row of a card: what it is called, a line that says what it does, and at the right
/// the control that sets it. Every setting of the shell looks like this, and Meerkat draws the
/// options of a widget with it, so a section a widget draws itself reads the same when it is built
/// from these rows. A row draws a line above itself; in a card with the theme
/// <c>Overlay.SettingsCard</c> the line of the first row lies on the edge of the card.
/// </summary>
public sealed class SettingRow : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<SettingRow, string?>(nameof(Title));

    public static readonly StyledProperty<string?> HintProperty =
        AvaloniaProperty.Register<SettingRow, string?>(nameof(Hint));

    public static readonly StyledProperty<bool> IsChangedProperty =
        AvaloniaProperty.Register<SettingRow, bool>(nameof(IsChanged));

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>What the setting does, in a line below its title; null leaves the line out.</summary>
    public string? Hint
    {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>True while the setting differs from what Meerkat starts with; the row is marked then.</summary>
    public bool IsChanged
    {
        get => GetValue(IsChangedProperty);
        set => SetValue(IsChangedProperty, value);
    }
}
