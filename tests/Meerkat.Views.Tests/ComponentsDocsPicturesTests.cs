using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Meerkat.Views.Tests;

/// <summary>
/// The pictures of the page "Components" of the documentation for plugins. The page is where they
/// come from: every example on it is read, drawn with the theme of the shell and written as the
/// picture that stands above it. So an example that the theme no longer understands fails here, and
/// a picture cannot show anything but what the XAML below it says.
/// </summary>
public partial class ComponentsDocsPicturesTests
{
    private static readonly string Page = Path.Combine(FindRoot(), "docs", "plugins", "components.md");

    public static TheoryData<string, string> Examples()
    {
        var data = new TheoryData<string, string>();
        foreach (var name in Read().Keys)
        {
            data.Add(name, "dark");
            data.Add(name, "light");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public Task AnExampleOfThePage_IsDrawnAsItIsWritten(string name, string look) => Headless.Run(() =>
    {
        var xaml = Read()[name];
        var example = (Control)AvaloniaRuntimeXamlLoader.Parse(WithNamespace(xaml));
        // One width for all, so that the two looks of every group stand side by side and the groups in line.
        var surface = new Border { Child = example, Padding = new Thickness(20), Width = 360 };
        surface[!Border.BackgroundProperty] = surface.GetResourceObservable("Overlay.SurfaceSolid").ToBinding();
        var window = new Window { Content = surface, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();

        DocsPicturesTests.Picture(window, $"components-{name}", look);

        // A key that the theme does not have shows nothing and says nothing, so it is asked for here.
        var variant = look == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        Assert.All(
            Keys().Matches(xaml).Select(match => match.Value).Distinct(),
            key => Assert.True(window.TryFindResource(key, variant, out var found) && found is not null, $"The theme has no {key}."));
        Assert.True(example.Bounds.Width > 0 && example.Bounds.Height > 0);
        window.Close();
    });

    [Fact]
    public void EveryPictureOfThePage_HasAnExample_InBothLooks()
    {
        var text = File.ReadAllText(Page);
        var examples = Read();
        var pictures = Pictures().Matches(text).Select(match => (Name: match.Groups[1].Value, Look: match.Groups[2].Value)).ToList();

        Assert.NotEmpty(examples);
        Assert.Equal(
            examples.Keys.SelectMany(name => new[] { (name, "dark"), (name, "light") }).Order(),
            pictures.Order());
    }

    /// <summary>The examples of the page by the name of their picture: the first XAML after "components-name-dark.png".</summary>
    private static Dictionary<string, string> Read()
    {
        var text = File.ReadAllText(Page).ReplaceLineEndings("\n");
        var examples = new Dictionary<string, string>();
        foreach (Match picture in Pictures().Matches(text))
        {
            if (picture.Groups[2].Value != "dark")
            {
                continue;
            }

            var example = Example().Match(text, picture.Index);
            Assert.True(example.Success, $"No example follows the picture of {picture.Groups[1].Value}.");
            examples.Add(picture.Groups[1].Value, example.Groups[1].Value);
        }

        return examples;
    }

    // An example begins with its element, as it stands in a view that has the namespace already.
    private static string WithNamespace(string xaml) =>
        FirstElement().Replace(xaml, "$0 xmlns=\"https://github.com/avaloniaui\"", 1);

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

    [GeneratedRegex(@"\(\.\./images/components-([a-z]+)-(dark|light)\.png\)")]
    private static partial Regex Pictures();

    [GeneratedRegex(@"```xml\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex(@"^\s*<[A-Za-z]+")]
    private static partial Regex FirstElement();

    [GeneratedRegex(@"Overlay\.[A-Za-z]+")]
    private static partial Regex Keys();
}
