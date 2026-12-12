using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Meerkat.Storybook;

/// <summary>
/// The storybook: at the left the components to choose from; in the middle the one that is chosen,
/// in its states and in both looks, or the overview of its group; at the right its XAML to change
/// with the rules for using it, what its group is about, and the keys it takes from the theme.
/// What it shows comes from a <see cref="StorybookViewModel"/>; here is only what belongs to the
/// page itself: the colours of the XAML, the clipboard and the key that leads to the search.
/// </summary>
internal sealed partial class StoryPage : UserControl
{
    private static readonly (string Part, IBrush Colour)[] CodeColours =
    [
        ("comment", Brush.Parse("#FF6B7280")),
        ("tag", Brush.Parse("#FFF0A35E")),
        ("name", Brush.Parse("#FFE5C07B")),
        ("value", Brush.Parse("#FF98C379")),
    ];

    private static readonly IBrush CodeText = Brush.Parse("#FFD7DAE0");

    public StoryPage()
    {
        InitializeComponent();
        Xaml.GetObservable(TextBox.TextProperty).Subscribe(new Listener(text => Code.Inlines = Colour(text ?? string.Empty)));

        // Ctrl+K leads to the search, from wherever the keyboard is.
        AddHandler(
            KeyDownEvent,
            (_, pressed) =>
            {
                if (pressed.Key == Key.K && pressed.KeyModifiers == KeyModifiers.Control)
                {
                    Find.Focus();
                    Find.SelectAll();
                    pressed.Handled = true;
                }
            },
            RoutingStrategies.Tunnel);
    }

    /// <summary>Writes the XAML in the colours of its parts, for the text below the box it is typed into.</summary>
    internal static InlineCollection Colour(string xaml)
    {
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
        return inlines;
    }

    // The XAML is copied from the bar at the top and from the corner of the box it stands in.
    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (sender is Button copy && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard && copy.Content is not "Copied")
        {
            var says = copy.Content;
            await clipboard.SetTextAsync(Xaml.Text);
            copy.Content = "Copied";
            DispatcherTimer.RunOnce(() => copy.Content = says, TimeSpan.FromSeconds(1.5));
        }
    }

    private void OnReset(object? sender, RoutedEventArgs e) => (DataContext as StorybookViewModel)?.Reset();

    [GeneratedRegex(@"(?<comment><!--.*?-->)|(?<tag></?[A-Za-z][\w.:]*)|(?<name>[A-Za-z][\w.:]*)(?==)|(?<value>""[^""]*"")", RegexOptions.Singleline)]
    private static partial Regex CodeParts();

    private sealed class Listener(Action<string?> next) : IObserver<string?>
    {
        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(string? value) => next(value);
    }
}

/// <summary>A pause of the dispatcher: what is asked for happens once nothing more was asked for 300 ms.</summary>
internal sealed class TypingPause : IPause
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private Action? _then;

    public TypingPause() => _timer.Tick += (_, _) =>
    {
        _timer.Stop();
        _then?.Invoke();
    };

    public void After(Action then)
    {
        _then = then;
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel() => _timer.Stop();
}
