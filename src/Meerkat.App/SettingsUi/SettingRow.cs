using Avalonia;
using Avalonia.Controls;

namespace Meerkat.App.SettingsUi;

/// <summary>
/// One setting as a row of a card: what it is called, a line that says what it does, and at the right
/// the control that sets it. Every setting of the shell looks like this, so a page reads the same
/// wherever it is opened.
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
