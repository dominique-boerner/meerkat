using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Meerkat.Storybook;

/// <summary>
/// The storybook: at the left the components to choose from; in the middle the one that is chosen,
/// in its states and in both looks, or the overview of its group; at the right its XAML to change
/// with the rules for using it, what its group is about, and the keys it takes from the theme.
/// </summary>
internal sealed partial class StoryPage
{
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

    private static readonly (string Part, IBrush Colour)[] CodeColours =
    [
        ("comment", Brush.Parse("#FF6B7280")),
        ("tag", Brush.Parse("#FFF0A35E")),
        ("name", Brush.Parse("#FFE5C07B")),
        ("value", Brush.Parse("#FF98C379")),
    ];

    private static readonly IBrush CodeText = Brush.Parse("#FFD7DAE0");

    private readonly Control _page;
    private readonly Action<ThemeVariant> _setLook;
    private readonly StackPanel _content;
    private readonly TextBox _xaml;
    private readonly Dictionary<string, RadioButton> _entries = new(StringComparer.OrdinalIgnoreCase);
    private StoryGroup? _group;
    private Component? _component;
    private int _drawn;

    // The look that was chosen last. The buttons are not asked: when one is switched on, the one before it is not yet off.
    private string _look = "Both";

    private StoryPage(IReadOnlyList<StoryGroup> groups, Action<ThemeVariant> setLook)
    {
        _page = Parse(Chrome.Page);
        _setLook = setLook;
        _content = Named<StackPanel>(_page, "Content");
        _xaml = Named<TextBox>(_page, "Xaml");

        Named<TextBlock>(_page, "Version").Text = "Contracts " + typeof(Abstractions.Accounts.AccountInput).Assembly.GetName().Version?.ToString(3);
        foreach (var look in new[] { "Dark", "Light", "Both" })
        {
            Named<RadioButton>(_page, look).IsCheckedChanged += (sender, _) =>
            {
                if (((RadioButton)sender!).IsChecked == true)
                {
                    _look = look;
                    _setLook(look == "Light" ? ThemeVariant.Light : ThemeVariant.Dark);
                    Draw();
                }
            };
        }

        foreach (var (tab, view) in new[] { ("ShowXaml", "XamlView"), ("ShowNotes", "NotesView"), ("ShowTokens", "TokensView") })
        {
            Named<RadioButton>(_page, tab).IsCheckedChanged += (sender, _) =>
                Named<Control>(_page, view).IsVisible = ((RadioButton)sender!).IsChecked == true;
        }

        // Drawing reads the XAML anew, which takes a moment; while it is being typed, that waits for a pause.
        var pause = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        pause.Tick += (_, _) =>
        {
            pause.Stop();
            Draw();
        };
        _xaml.TextChanged += (_, _) =>
        {
            Colour(_xaml.Text ?? string.Empty);
            pause.Stop();
            if (_xaml.Text == Original)
            {
                Draw();
            }
            else
            {
                pause.Start();
            }
        };
        Named<Button>(_page, "Reset").Click += (_, _) => _xaml.Text = Original;

        // The XAML is copied from the bar at the top and from the corner of the box it stands in.
        foreach (var copy in new[] { Named<Button>(_page, "Copy"), Named<Button>(_page, "CopyCode") })
        {
            var says = copy.Content;
            copy.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(_page)?.Clipboard is { } clipboard)
                {
                    await clipboard.SetTextAsync(_xaml.Text);
                    copy.Content = "Copied";
                    DispatcherTimer.RunOnce(() => copy.Content = says, TimeSpan.FromSeconds(1.5));
                }
            };
        }

        Fill(groups);

        // Ctrl+K leads to the search, from wherever the keyboard is.
        var find = Named<TextBox>(_page, "Find");
        _page.AddHandler(
            InputElement.KeyDownEvent,
            (_, pressed) =>
            {
                if (pressed.Key == Key.K && pressed.KeyModifiers == KeyModifiers.Control)
                {
                    find.Focus();
                    find.SelectAll();
                    pressed.Handled = true;
                }
            },
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private string? Original => _component?.Xaml ?? _group?.Xaml;

    /// <param name="groups">The groups of components to show.</param>
    /// <param name="setLook">Sets the look of the whole page.</param>
    /// <param name="first">The story to begin with, as "Group/Component", from the address of the page; else the first overview.</param>
    /// <param name="look">The look to begin with: "dark", "light", or both side by side.</param>
    public static Control Create(IReadOnlyList<StoryGroup> groups, Action<ThemeVariant> setLook, string? first = null, string? look = null)
    {
        var page = new StoryPage(groups, setLook);
        Named<RadioButton>(page._page, look switch { "light" => "Light", "dark" => "Dark", _ => "Both" }).IsChecked = true;
        (page._entries.GetValueOrDefault(first ?? string.Empty) ?? page._entries.Values.FirstOrDefault())?.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        return page._page;
    }

    private void Fill(IReadOnlyList<StoryGroup> groups)
    {
        var tree = Named<StackPanel>(_page, "Tree");
        var theme = (ControlTheme)_page.Resources["Story"]!;
        var lists = new List<(Control Heading, string Title, List<RadioButton> Entries)>();
        foreach (var group in groups)
        {
            var heading = Parse(Chrome.TreeHeading);
            Named<TextBlock>(heading, "Title").Text = group.Title.ToUpperInvariant();
            Named<TextBlock>(heading, "Count").Text = group.Components.Count.ToString(CultureInfo.InvariantCulture);
            tree.Children.Add(heading);

            var entries = new List<RadioButton>();
            foreach (var component in group.Components.Prepend(null))
            {
                var entry = new RadioButton
                {
                    Theme = theme,
                    GroupName = "StorybookStories",
                    Content = component?.Name ?? "Overview",
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                entry.IsCheckedChanged += (_, _) =>
                {
                    if (entry.IsChecked == true)
                    {
                        Show(group, component);
                    }
                };
                tree.Children.Add(entry);
                entries.Add(entry);
                _entries[group.Title + "/" + entry.Content] = entry;
            }

            lists.Add((heading, group.Title, entries));
        }

        // A group whose name is what was typed stays whole; of the others, the stories that are.
        var find = Named<TextBox>(_page, "Find");
        find.TextChanged += (_, _) =>
        {
            var wanted = find.Text?.Trim() ?? string.Empty;
            foreach (var (heading, title, entries) in lists)
            {
                var whole = title.Contains(wanted, StringComparison.OrdinalIgnoreCase);
                foreach (var entry in entries)
                {
                    entry.IsVisible = whole || ((string)entry.Content!).Contains(wanted, StringComparison.OrdinalIgnoreCase);
                }

                heading.IsVisible = entries.Exists(entry => entry.IsVisible);
            }
        };
    }

    private void Show(StoryGroup group, Component? component)
    {
        _group = group;
        _component = component;
        Named<TextBlock>(_page, "Group").Text = group.Title;
        Named<TextBlock>(_page, "Name").Text = component?.Name ?? "Overview";
        Named<Border>(_page, "KeyChip").IsVisible = component?.Key is not null;
        Named<TextBlock>(_page, "Key").Text = component?.Key;
        Named<TextBlock>(_page, "Heading").Text = component?.Name ?? group.Title;
        var summary = Named<TextBlock>(_page, "Summary");
        var said = component?.Rules ?? group.Rules;
        summary.Text = component?.Summary ?? group.Summary;
        var rules = Named<StackPanel>(_page, "Rules");
        rules.Children.Clear();
        foreach (var sentence in said)
        {
            var rule = Parse(Chrome.Rule);
            Named<TextBlock>(rule, "Text").Text = sentence;
            rules.Children.Add(rule);
        }

        Named<StackPanel>(_page, "RulesView").IsVisible = said.Count > 0;
        summary.IsVisible = !string.IsNullOrEmpty(summary.Text);
        Named<TextBlock>(_page, "Notes").Text = string.Join(
            "\n\n",
            [group.Summary, .. group.Rules, .. group.Components.Select(part => part.Name + ": " + string.Join(' ', [part.Summary, .. part.Rules]))]);

        // Setting the text draws the story; the same text again would not, so it is drawn here then.
        if (_xaml.Text == Original)
        {
            Draw();
        }
        else
        {
            _xaml.Text = Original;
        }
    }

    /// <summary>Draws the story from the XAML as it stands in the editor. What was drawn last stays while the XAML does not hold.</summary>
    private void Draw()
    {
        if (_group is null)
        {
            return;
        }

        var xaml = _xaml.Text ?? string.Empty;
        var problem = Named<TextBlock>(_page, "Problem");
        Named<Button>(_page, "Reset").IsVisible = xaml != Original;
        try
        {
            Control[] boxes = _component is null
                ? [Box("Example", () => Parse(Apart(xaml))), Cards(_group)]
                : [Box(HasStates(xaml) ? "States" : "As it looks", () => Table(Stories.Variants(xaml)))];
            _content.Children.Clear();
            _content.Children.AddRange(boxes);
            ShowTokens(xaml);
            problem.IsVisible = false;
        }
        catch (Exception exception)
        {
            problem.Text = exception.Message;
            problem.IsVisible = true;
        }
    }

    private static bool HasStates(string xaml) => Stories.Variants(xaml).Any(variant => Interactive.Contains(variant.Kind));

    /// <summary>A box that shows the same in the look that is chosen, or in both, one below the other.</summary>
    private Control Box(string title, Func<Control> draw)
    {
        var box = Parse(Chrome.Box);
        Named<TextBlock>(box, "Title").Text = title;
        ThemeVariant[] looks = _look switch
        {
            "Light" => [ThemeVariant.Light],
            "Dark" => [ThemeVariant.Dark],
            _ => [ThemeVariant.Dark, ThemeVariant.Light],
        };
        foreach (var look in looks)
        {
            var stage = (ThemeVariantScope)Parse(Chrome.Stage);
            stage.RequestedThemeVariant = look;
            Named<Border>(stage, "Dots").Background = (IBrush)_page.Resources["Dots"]!;
            Named<ContentControl>(stage, "Shown").Content = draw();
            Named<StackPanel>(box, "Body").Children.Add(stage);
        }

        return box;
    }

    /// <summary>A row for every component and a column for every state; what has no states is shown as it is.</summary>
    private Grid Table(IReadOnlyList<Variant> variants)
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

    /// <summary>The components of a group as cards; a card leads to its component.</summary>
    private WrapPanel Cards(StoryGroup group)
    {
        var cards = new WrapPanel { ItemSpacing = 14, LineSpacing = 14 };
        foreach (var component in group.Components)
        {
            var content = Parse(Chrome.CardContent);
            Named<Border>(content, "Dots").Background = (IBrush)_page.Resources["Dots"]!;
            Named<ContentControl>(content, "Shown").Content = Parse(Apart(component.Xaml));
            Named<TextBlock>(content, "Name").Text = component.Name;
            Named<TextBlock>(content, "Summary").Text = component.Summary;
            Named<TextBlock>(content, "Summary").IsVisible = component.Summary.Length > 0;
            Named<TextBlock>(content, "Key").Text = component.Key ?? "Needs no theme";
            var card = new Button { Theme = (ControlTheme)_page.Resources["Card"]!, Content = content, Padding = default };
            card.Click += (_, _) => _entries[group.Title + "/" + component.Name].IsChecked = true;
            cards.Children.Add(card);
        }

        return cards;
    }

    /// <summary>The keys the XAML takes from the theme, and what each is in the dark and in the light look.</summary>
    private void ShowTokens(string xaml)
    {
        var tokens = Named<StackPanel>(_page, "Tokens");
        tokens.Children.Clear();
        foreach (var key in Stories.Keys(xaml))
        {
            var token = Parse(Chrome.Token);
            Named<TextBlock>(token, "Key").Text = key;
            foreach (var look in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                var value = Parse(Chrome.TokenValue);
                var found = Application.Current!.TryGetResource(key, look, out var resource) ? resource : null;
                Named<Border>(value, "Swatch").Background = found as IBrush;
                Named<Border>(value, "Swatch").IsVisible = found is IBrush;
                Named<TextBlock>(value, "Value").Text = found switch
                {
                    ISolidColorBrush brush => $"{look}: {Colour(brush)}",
                    ControlTheme theme => $"Control theme for {theme.TargetType?.Name}",
                    FontFamily font => "Font: " + font.Name.Split(',')[0],
                    null => "Not in the theme",
                    _ => found.GetType().Name,
                };
                Named<StackPanel>(token, "Values").Children.Add(value);

                // What is no colour is the same in both looks.
                if (found is not IBrush)
                {
                    break;
                }
            }

            tokens.Children.Add(token);
        }
    }

    /// <summary>Writes the XAML in the colours of its parts, below the box it is typed into.</summary>
    private void Colour(string xaml)
    {
        var code = Named<TextBlock>(_page, "Code");
        var inlines = new InlineCollection();
        var at = 0;
        foreach (Match part in CodeParts().Matches(xaml))
        {
            if (part.Index > at)
            {
                inlines.Add(new Run(xaml[at..part.Index]) { Foreground = CodeText });
            }

            var colour = CodeColours.First(known => part.Groups[known.Part].Success).Colour;
            inlines.Add(new Run(part.Value) { Foreground = colour });
            at = part.Index + part.Length;
        }

        inlines.Add(new Run(xaml[at..]) { Foreground = CodeText });
        code.Inlines = inlines;
    }

    private static string Colour(ISolidColorBrush brush)
    {
        var colour = brush.Color;
        var alpha = colour.A / 255d * brush.Opacity;
        var hex = string.Create(CultureInfo.InvariantCulture, $"#{colour.R:X2}{colour.G:X2}{colour.B:X2}");
        return alpha >= 0.995 ? hex : string.Create(CultureInfo.InvariantCulture, $"{hex} at {alpha:P0}");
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

    private static T Named<T>(Control root, string name)
        where T : Control =>
        root.FindControl<T>(name) ?? throw new InvalidOperationException($"The page has no {name}.");

    // Radio buttons of one name are one choice wherever they stand, so what is drawn gets a name of its own.
    private string Apart(string xaml) => GroupName().Replace(xaml, $"GroupName=\"$1-{++_drawn}\"");

    [GeneratedRegex(@"(?<comment><!--.*?-->)|(?<tag></?[A-Za-z][\w.:]*)|(?<name>[A-Za-z][\w.:]*)(?==)|(?<value>""[^""]*"")", RegexOptions.Singleline)]
    private static partial Regex CodeParts();

    [GeneratedRegex(@"^\s*<[A-Za-z][\w.:]*")]
    private static partial Regex FirstElement();

    [GeneratedRegex("GroupName=\"([^\"]*)\"")]
    private static partial Regex GroupName();
}
