using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;

namespace Meerkat.Storybook;

/// <summary>What a <see cref="StoryView"/> draws: the XAML of a story, as it is or as a table of its states.</summary>
/// <param name="ShowsStates">True to draw every component of the XAML in a row of its own, with a column for each state.</param>
internal sealed record StorySource(string Xaml, bool ShowsStates);

/// <summary>
/// Draws a story from its XAML, which is read while the page runs: it is typed into in the browser,
/// and the build cannot know it. A component is drawn at rest, under the pointer, with the keyboard
/// in it and switched off, each held as it is.
/// </summary>
internal sealed partial class StoryView : ContentControl
{
    public static readonly StyledProperty<StorySource?> SourceProperty = AvaloniaProperty.Register<StoryView, StorySource?>(nameof(Source));

    private const string Namespace = " xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    // What the user can put the pointer on, tab to and switch off, and so has states to show.
    private static readonly string[] Interactive = ["Button", "ToggleButton", "RadioButton", "TextBox", "ComboBox", "CheckBox", "Slider"];

    // What the theme draws differently while the keyboard is in it; a button shows that only to who tabs to it.
    private static readonly string[] ShowsFocus = ["TextBox", "ComboBox"];
    private static readonly string[] Wide = ["TextBox", "ComboBox", "Slider", "ProgressBar", "Border"];
    private static readonly (string Title, string[] Classes, bool Enabled)[] States =
    [
        ("Rest", [], true),
        ("Hover", [":pointerover"], true),
        ("Focus", [":focus", ":focus-visible", ":focus-within"], true),
        ("Disabled", [":disabled"], false),
    ];

    private static int _drawn;

    public StorySource? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(ContentControl);

    /// <summary>True for XAML that holds something with states, which is then shown as a table of them.</summary>
    public static bool HasStates(string xaml) => Stories.Variants(xaml).Any(variant => Interactive.Contains(variant.Kind));

    /// <summary>What the source draws. Fails for XAML that does not hold.</summary>
    public static Control Build(StorySource source) =>
        source.ShowsStates ? Table(Stories.Variants(source.Xaml)) : Parse(Apart(source.Xaml));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != SourceProperty)
        {
            return;
        }

        try
        {
            Content = Source is { } source ? Build(source) : null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The page hands over only what it drew once already; what was shown stays if that fails all the same.
        }
    }

    /// <summary>A row for every component and a column for every state; what has no states is shown as it is.</summary>
    private static Grid Table(IReadOnlyList<Variant> variants)
    {
        // With a column for what is switched off, a component that is written switched off says nothing more.
        var interactive = variants.Any(variant => Interactive.Contains(variant.Kind));
        variants = interactive ? [.. variants.Where(variant => !variant.Xaml.Contains("IsEnabled=\"False\"", StringComparison.Ordinal))] : variants;
        var states = !interactive ? States[..1]
            : [.. States.Where(state => state.Title != "Focus" || variants.Any(variant => ShowsFocus.Contains(variant.Kind)))];
        var table = new Grid { ColumnSpacing = 18, RowSpacing = 14 };
        table.ColumnDefinitions.Add(new ColumnDefinition(104, GridUnitType.Pixel));
        table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var column = 0; column < states.Length; column++)
        {
            table.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            if (states.Length > 1)
            {
                Place(table, Small(states[column].Title), 0, column + 1);
            }
        }

        for (var row = 0; row < variants.Count; row++)
        {
            var variant = variants[row];
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Place(table, Small(variant.Label), row + 1, 0);
            for (var column = 0; column < states.Length; column++)
            {
                var (state, classes, enabled) = states[column];
                if (state == "Focus" && !ShowsFocus.Contains(variant.Kind))
                {
                    continue;
                }

                var shown = Parse(Apart(variant.Xaml));
                if (!enabled)
                {
                    shown.IsEnabled = false;
                }

                foreach (var name in classes.Where(_ => Interactive.Contains(variant.Kind)))
                {
                    ((IPseudoClasses)shown.Classes).Set(name, true);
                }

                // Only what is at rest answers the pointer; the other states are held as they are.
                var cell = new Border { Child = shown, IsHitTestVisible = column == 0, VerticalAlignment = VerticalAlignment.Center };
                if (Wide.Contains(variant.Kind))
                {
                    cell.Width = states.Length > 1 ? 150 : 320;
                }

                Place(table, cell, row + 1, column + 1);
            }
        }

        return table;
    }

    private static TextBlock Small(string text)
    {
        var small = new TextBlock { Text = text, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        small[!TextBlock.ForegroundProperty] = small.GetResourceObservable("Overlay.TextMuted").ToBinding();
        small[!TextBlock.FontFamilyProperty] = small.GetResourceObservable("Overlay.MonoFont").ToBinding();
        return small;
    }

    private static void Place(Grid grid, Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    // An example begins with its element, as it stands in a view that has the namespaces already.
    private static Control Parse(string xaml) =>
        (Control)AvaloniaRuntimeXamlLoader.Parse(FirstElement().Replace(xaml, "$0" + Namespace, 1));

    // Radio buttons of one name are one choice wherever they stand, so what is drawn gets a name of its own.
    private static string Apart(string xaml) => GroupName().Replace(xaml, name => $"GroupName=\"{name.Groups[1].Value}-{Interlocked.Increment(ref _drawn)}\"");

    [GeneratedRegex(@"^\s*<[A-Za-z][\w.:]*")]
    private static partial Regex FirstElement();

    [GeneratedRegex("GroupName=\"([^\"]*)\"")]
    private static partial Regex GroupName();
}
