using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Meerkat.Storybook;

namespace Meerkat.Views.Tests;

/// <summary>
/// The page of the storybook itself, <c>tools/Storybook/StoryPage.axaml</c>, and what it shows. It is
/// compiled into these tests as it is into the storybook, and drawn in a window no display shows.
/// </summary>
public class StorybookPageTests
{
    private static readonly IReadOnlyList<StoryGroup> Groups = Stories.Read(
    [
        ("Buttons/Overview.xml", "<!--\n  What is pressed.\n\n  @rule One primary button.\n-->\n<StackPanel><Button Content=\"All\" /></StackPanel>"),
        ("Buttons/Chip.xml", "<!--\n  A filter.\n\n  @rule Short words.\n-->\n<ToggleButton Theme=\"{DynamicResource Overlay.Chip}\" Content=\"Open\" />"),
        ("Text/Overview.xml", "<!-- What is read. -->\n<TextBlock Text=\"Read\" />"),
        ("Text/Hint.xml", "<!-- A line below. -->\n<TextBlock Theme=\"{DynamicResource Overlay.Hint}\" Text=\"Below\" />"),
    ]);

    [Fact]
    public void ItBeginsWithTheFirstOverview_OrWithWhatTheAddressNames()
    {
        var first = Book();
        var named = Book(first: "text/hint", look: "light");

        Assert.Equal("Buttons/Overview", first.Selected!.Address);
        Assert.True(first.IsBoth);
        Assert.Equal("Text/Hint", named.Selected!.Address);
        Assert.True(named.IsLight);
        Assert.Equal(ThemeVariant.Light, named.PageLook);
        Assert.Equal("Buttons/Overview", Book(first: "No/Such").Selected!.Address);
    }

    [Fact]
    public void AnOverview_ShowsItsExampleAndACardForEveryComponent_AndACardLeadsThere()
    {
        var book = Book();

        Assert.Equal(("Buttons", "Overview", "Buttons", false), (book.GroupTitle, book.Name, book.Heading, book.HasKey));
        Assert.Equal("What is pressed.", book.Summary);
        Assert.Equal(["One primary button."], book.Rules);
        var box = Assert.IsType<BoxViewModel>(book.Content[0]);
        Assert.Equal("Example", box.Title);
        Assert.False(box.Stages[0].Source.ShowsStates);
        var card = Assert.Single(Assert.IsType<CardsViewModel>(book.Content[1]).Cards);
        Assert.Equal(("Chip", "A filter.", "Overlay.Chip"), (card.Name, card.Summary, card.Key));

        card.Choose.Execute(null);

        Assert.Equal("Buttons/Chip", book.Selected!.Address);
        Assert.True(book.Selected.IsSelected);
        Assert.False(book.Groups[0].Entries[0].IsSelected);
    }

    [Fact]
    public void AComponent_ShowsItsStates_ItsRulesAndTheKeysItTakesFromTheTheme()
    {
        var book = Book(first: "Buttons/Chip");

        Assert.Equal(("Chip", "Chip", "Overlay.Chip", true), (book.Name, book.Heading, book.Key, book.HasKey));
        Assert.Equal(["Short words."], book.Rules);
        Assert.Contains("Chip: A filter. Short words.", book.Notes, StringComparison.Ordinal);
        var box = Assert.IsType<BoxViewModel>(Assert.Single(book.Content));
        Assert.Equal("States", box.Title);
        Assert.True(box.Stages[0].Source.ShowsStates);
        var token = Assert.Single(book.Tokens);
        Assert.Equal("Overlay.Chip", token.Key);
        Assert.Equal("Not in the theme", Assert.Single(token.Values).Text);

        // What has nothing to press is shown as it looks.
        book.Selected = book.Groups[1].Entries[1];
        Assert.Equal("As it looks", Assert.IsType<BoxViewModel>(Assert.Single(book.Content)).Title);
    }

    [Fact]
    public void TheLook_SaysInWhichLooksAStoryIsShown_AndTheLookOfThePage()
    {
        var book = Book();
        Assert.Equal([ThemeVariant.Dark, ThemeVariant.Light], Looks(book));
        Assert.Equal(ThemeVariant.Dark, book.PageLook);

        // As the buttons do it: the one that is pressed goes on, and then the one before it goes off.
        book.IsLight = true;
        book.IsBoth = false;

        Assert.Equal((StorybookViewModel.Light, false, true), (book.Look, book.IsBoth, book.IsLight));
        Assert.Equal([ThemeVariant.Light], Looks(book));
        Assert.Equal(ThemeVariant.Light, book.PageLook);

        book.IsDark = true;
        Assert.Equal([ThemeVariant.Dark], Looks(book));
        Assert.Equal(ThemeVariant.Dark, book.PageLook);
    }

    [Fact]
    public void TheSearch_KeepsAGroupOfThatNameWhole_AndOfTheOthersTheStoriesOfThatName()
    {
        var book = Book();

        book.Search = " hint ";
        Assert.Equal([false, true], book.Groups.Select(group => group.IsVisible));
        Assert.Equal([false, true], book.Groups[1].Entries.Select(entry => entry.IsVisible));

        book.Search = "BUTT";
        Assert.Equal([true, false], book.Groups.Select(group => group.IsVisible));
        Assert.All(book.Groups[0].Entries, entry => Assert.True(entry.IsVisible));

        book.Search = string.Empty;
        Assert.All(book.Groups.SelectMany(group => group.Entries), entry => Assert.True(entry.IsVisible));
    }

    [Fact]
    public void XamlThatIsTyped_IsDrawnAfterAPause_AndWhatDoesNotHoldLeavesWhatWasDrawn()
    {
        var pause = new Pause();
        var book = Book(pause: pause, check: source => _ = source.Xaml.Contains("<<", StringComparison.Ordinal) ? throw new FormatException("No XAML.") : 0);
        var drawn = book.Content;

        book.Xaml = "<TextBlock Text=\"New\" />";
        Assert.True(book.IsChanged);
        Assert.Same(drawn, book.Content);

        pause.Elapse();
        Assert.NotSame(drawn, book.Content);
        Assert.Equal("<TextBlock Text=\"New\" />", Assert.IsType<BoxViewModel>(book.Content[0]).Stages[0].Source.Xaml);

        drawn = book.Content;
        book.Xaml = "<<";
        pause.Elapse();
        Assert.Equal(("No XAML.", true), (book.Problem, book.HasProblem));
        Assert.Same(drawn, book.Content);

        // Back to what the story came with: drawn at once, and nothing is waited for any more.
        book.Reset();
        Assert.Equal((false, false, false), (book.IsChanged, book.HasProblem, pause.Waits));
        Assert.Equal(book.Selected!.Xaml, Assert.IsType<BoxViewModel>(book.Content[0]).Stages[0].Source.Xaml);
    }

    [Fact]
    public void AnotherStory_TakesTheXamlThatWasTypedAway()
    {
        var pause = new Pause();
        var book = Book(pause: pause);
        book.Xaml = "<TextBlock Text=\"New\" />";

        book.Groups[1].Entries[1].IsSelected = true;

        Assert.Equal(("Text/Hint", false, false), (book.Selected!.Address, book.IsChanged, pause.Waits));
        Assert.Equal(book.Selected.Xaml, book.Xaml);
    }

    // The page as the browser shows it, with the stories of the storybook: every story is chosen once.
    [Fact]
    public Task ThePage_DrawsEveryStoryThatIsChosen() => Headless.Run(() =>
    {
        var book = new StorybookViewModel(Stories.Read(), "2.6.0", new Pause());
        var page = new StoryPage { DataContext = book };
        var window = new Window { Content = page, Width = 1500, Height = 900 };
        window.Resources[StoryAccounts.Key] = new StoryAccounts();
        window.Show();
        Headless.Settle(window);

        var entries = book.Groups.SelectMany(group => group.Entries).ToList();
        Assert.Equal(entries.Count, page.GetVisualDescendants().OfType<RadioButton>().Count(button => button.GroupName == "StorybookStories"));
        Assert.Contains("Contracts 2.6.0", window.Visible<TextBlock>().Select(text => text.Text));
        foreach (var entry in entries)
        {
            entry.IsSelected = true;
            Headless.Settle(window);

            Assert.False(book.HasProblem, $"{entry.Address}: {book.Problem}");
            var views = page.GetVisualDescendants().OfType<StoryView>().ToList();

            // Both looks, and for an overview a card for every component of its group.
            Assert.Equal(2 + (entry.Component is null ? entry.Group.Components.Count : 0), views.Count);
            Assert.All(views, view => Assert.True(view.Content is Control, $"{entry.Address} is not drawn."));
            Assert.Single(page.GetVisualDescendants().OfType<RadioButton>(), button => button.GroupName == "StorybookStories" && button.IsChecked == true);
            Assert.Contains(entry.Component?.Name ?? entry.Group.Title, window.Visible<TextBlock>().Select(text => text.Text));
        }

        window.Close();
    });

    [Fact]
    public Task ThePage_ShowsWhatIsTyped_AndWhyItCannotBeDrawn() => Headless.Run(() =>
    {
        var pause = new Pause();
        var book = new StorybookViewModel(Stories.Read(), "2.6.0", pause);
        var page = new StoryPage { DataContext = book };
        var window = new Window { Content = page, Width = 1500, Height = 900 };
        window.Show();
        Headless.Settle(window);
        var editor = page.GetVisualDescendants().OfType<TextBox>().Single(box => box.AcceptsReturn);
        Assert.Equal(book.Xaml, editor.Text);

        editor.Text = "<TextBlock Text=\"Typed here\" />";
        pause.Elapse();
        Headless.Settle(window);

        Assert.Contains("Typed here", window.Visible<TextBlock>().Select(text => text.Text));
        Assert.Contains("Reset", window.Visible<Button>().Select(button => button.Content));

        editor.Text = "<TextBlock Text=\"Typed";
        pause.Elapse();
        Headless.Settle(window);

        Assert.True(book.HasProblem);
        Assert.Contains(book.Problem, window.Visible<TextBlock>().Select(text => text.Text));
        Assert.Contains("Typed here", window.Visible<TextBlock>().Select(text => text.Text));
        window.Close();
    });

    private static StorybookViewModel Book(string? first = null, string? look = null, Pause? pause = null, Action<StorySource>? check = null) =>
        new(Groups, "2.6.0", pause ?? new Pause(), first, look, check ?? (_ => { }), (_, _) => null);

    private static IEnumerable<ThemeVariant> Looks(StorybookViewModel book) =>
        Assert.IsType<BoxViewModel>(book.Content[0]).Stages.Select(stage => stage.Look);

    /// <summary>A pause that is over when the test says so; without that, at once.</summary>
    private sealed class Pause : IPause
    {
        private Action? _then;

        public bool Waits => _then is not null;

        public void After(Action then) => _then = then;

        public void Cancel() => _then = null;

        public void Elapse()
        {
            var then = _then;
            _then = null;
            then?.Invoke();
        }
    }
}
