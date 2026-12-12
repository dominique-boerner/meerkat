using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Meerkat.Abstractions.Accounts;
using Meerkat.Storybook;

namespace Meerkat.Views.Tests;

/// <summary>
/// The stories of the storybook, <c>tools/Storybook/Stories</c>, which is what a plugin's author
/// sees of the theme and the controls of the contracts. They are read here as the storybook reads
/// them and drawn with the theme of the shell, so a story that Meerkat no longer understands fails
/// here and not in a browser. What the contracts offer and no story shows fails here as well.
/// </summary>
public partial class StorybookTests
{
    private const string Namespaces = " xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    // Keys of the theme that are parts of other themes, or what a view has without asking for it.
    private static readonly string[] KeysWithoutStory =
    [
        "IconFont", // the font of Overlay.IconButton, which shows it
        "ScrollThumb", // a part of the scroll bar
        "SliderFill", // a part of the slider
        "Surface", // the bar and its cards, which the shell draws
        "SurfaceSolid", // the background of a page, which the panel provides
        "SwitchKnob", // a part of the switch
        "SwitchOff", // a part of the switch
        "Text", // the colour a text has without asking
        "TextBoxMenu", // the menu of a text box
        "TransparentRepeatButton", // a part of the scroll bar
        "UiFont", // the font a text has without asking
    ];

    // Controls of the contracts that no story can show, each with the reason. There is none: what
    // XAML alone cannot give, such as the accounts of the app, the storybook stands in for.
    private static readonly string[] ControlsWithoutStory = [];

    public static TheoryData<string, string> All()
    {
        var data = new TheoryData<string, string>();
        foreach (var (name, _) in Xaml())
        {
            data.Add(name, "dark");
            data.Add(name, "light");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public Task AStory_IsDrawn_AndEveryKeyItNamesIsInTheTheme(string story, string look) => Headless.Run(() =>
    {
        var xaml = Xaml().Single(known => known.Name == story).Xaml;
        var variant = look == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        var shown = Draw(xaml);
        var window = new Window { Content = shown, SizeToContent = SizeToContent.WidthAndHeight, RequestedThemeVariant = variant };

        // What the storybook gives a story that the app would give it.
        window.Resources[StoryAccounts.Key] = new StoryAccounts();
        window.Show();
        Headless.Settle(window);

        // A key that the theme does not have shows nothing and says nothing, so it is asked for here.
        Assert.All(
            Stories.Keys(xaml),
            key => Assert.True(window.TryFindResource(key, variant, out var found) && found is not null, $"The theme has no {key}."));
        Assert.True(shown.Bounds.Width > 0 && shown.Bounds.Height > 0);

        // The table of states draws each component of the example by itself.
        Assert.NotEmpty(Stories.Variants(xaml));
        Assert.All(Stories.Variants(xaml), part => Draw(part.Xaml));
        window.Close();
    });

    [Fact]
    public Task TheStoryOfTheAccountField_OffersTheAccountsTheStorybookStandsInWith() => Headless.Run(() =>
    {
        var window = new Window { Content = Draw(Xaml().Single(story => story.Name == "Accounts/AccountInput").Xaml), SizeToContent = SizeToContent.WidthAndHeight };
        window.Resources[StoryAccounts.Key] = new StoryAccounts();
        window.Show();
        Headless.Settle(window);

        // The account the first field names is one of them, so it is shown as chosen.
        Assert.Contains("GitLab Acme, read only", window.Visible<TextBlock>().Select(text => text.Text));
        window.Close();
    });

    [Fact]
    public void EveryStory_SaysWhatItShows()
    {
        var groups = Stories.Read();

        Assert.NotEmpty(groups);
        Assert.All(groups, group =>
        {
            Assert.False(string.IsNullOrWhiteSpace(group.Summary), $"{group.Title} does not say what it is about.");
            Assert.NotEmpty(group.Components);
            Assert.All(group.Components, part => Assert.False(string.IsNullOrWhiteSpace(part.Summary), $"{group.Title}/{part.Name} does not say what it is."));
        });
    }

    [Fact]
    public void EveryKeyOfTheTheme_HasAStory_OrIsNamedHereAsOneWithout()
    {
        var theme = File.ReadAllText(Path.Combine(FindRoot(), "src", "Meerkat.Abstractions", "Themes", "OverlayTheme.axaml"));
        var keys = ThemeKeys().Matches(theme).Select(match => match.Groups[1].Value).Distinct().ToList();
        var groups = Stories.Read();
        var shown = groups.SelectMany(group => group.Components.Select(part => part.Name))
            .Concat(groups.SelectMany(group => group.Components.Select(part => part.Xaml).Append(group.Xaml)).SelectMany(Stories.Keys).Select(key => key["Overlay.".Length..]))
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(keys);

        // A key that is added to the theme fails here until a story shows it; one that got a story leaves the list.
        Assert.Equal(KeysWithoutStory.Order(), keys.Where(key => !shown.Contains(key)).Order());
    }

    [Fact]
    public void EveryControlOfTheContracts_HasAStory_OrIsNamedHereAsOneWithout()
    {
        var controls = typeof(AccountInput).Assembly.GetExportedTypes()
            .Where(type => type.IsSubclassOf(typeof(Control)) && !type.IsAbstract)
            .Select(type => type.Name)
            .ToList();
        var xaml = string.Join('\n', Xaml().Select(story => story.Xaml));

        Assert.NotEmpty(controls);
        Assert.Equal(ControlsWithoutStory.Order(), controls.Where(control => !xaml.Contains(":" + control + " ", StringComparison.Ordinal)).Order());
    }

    /// <summary>Every story by its place in the storybook, "Group/Component", and its XAML.</summary>
    private static List<(string Name, string Xaml)> Xaml() =>
        [.. Stories.Read().SelectMany(group => group.Components
            .Select(part => (group.Title + "/" + part.Name, part.Xaml))
            .Prepend((group.Title + "/" + Stories.Overview, group.Xaml)))];

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Meerkat.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The tests do not run from within the repository.");
    }

    // An example begins with its element, as it stands in a view that has the namespaces already.
    private static Control Draw(string xaml) =>
        (Control)AvaloniaRuntimeXamlLoader.Parse(FirstElement().Replace(xaml, "$0" + Namespaces, 1));

    [GeneratedRegex(@"^\s*<[A-Za-z][\w.:]*")]
    private static partial Regex FirstElement();

    [GeneratedRegex(@"x:Key=""Overlay\.([A-Za-z]+)""")]
    private static partial Regex ThemeKeys();
}
