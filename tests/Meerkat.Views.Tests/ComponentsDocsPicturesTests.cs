using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Meerkat.Abstractions;
using Meerkat.App.Accounts;
using Meerkat.App.SettingsUi;

namespace Meerkat.Views.Tests;

/// <summary>
/// The pictures of the page "Components" of the documentation for plugins. The page is where they
/// come from: every example on it is read, drawn with the theme of the shell and written as the
/// picture that stands above it. An example in XAML is drawn as it is written. One in C# describes
/// an option of the settings; it has to be, word for word, an option of <see cref="ComponentOptions"/>,
/// which is compiled, and that option is drawn as the settings draw it. So an example that Meerkat
/// no longer understands fails here, and a picture cannot show anything but what stands below it.
/// </summary>
public partial class ComponentsDocsPicturesTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Page = Path.Combine(Root, "docs", "plugins", "components.md");
    private static readonly string OptionsSource = Path.Combine(Root, "tests", "Meerkat.Views.Tests", "ComponentOptions.cs");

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
        var (language, code) = Read()[name];
        var example = language == "xml" ? (Control)AvaloniaRuntimeXamlLoader.Parse(WithNamespace(code)) : Option(name, code);

        // One width for each kind, so that the pictures stand in line down the page. An option is a row
        // of the settings, with its title at the left and what is set at the right, and needs more room.
        var surface = new Border { Child = example, Padding = new Thickness(20), Width = language == "xml" ? 360 : 560 };
        surface[!Border.BackgroundProperty] = surface.GetResourceObservable("Overlay.SurfaceSolid").ToBinding();

        // The rows, the switch and the link of an option are those of the settings window, so that is where it stands.
        var window = language == "xml" ? new Window() : new SettingsWindow { Width = double.NaN, Height = double.NaN };
        window.Content = surface;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Show();

        DocsPicturesTests.Picture(window, $"components-{name}", look);

        // A key that the theme does not have shows nothing and says nothing, so it is asked for here.
        var variant = look == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        Assert.All(
            Keys().Matches(language == "xml" ? code : string.Empty).Select(match => match.Value).Distinct(),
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

    [Fact]
    public void EveryKindOfOption_IsShownOnThePage()
    {
        var shown = Read().Where(example => example.Value.Language == "csharp").Select(example => example.Key).Order();

        Assert.Equal(Marked().Keys.Order(), shown);

        // A kind of option that is added to the contracts fails here until the page shows it.
        var kinds = typeof(WidgetOption).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(WidgetOption))).Select(type => type.Name).Order();
        Assert.Equal(kinds, new ComponentOptions(null).Options.Select(option => option.GetType().Name).Distinct().Order());
    }

    /// <summary>The option an example describes, drawn as the settings draw it, with an account to choose where it asks for one.</summary>
    private static WidgetOptionsView Option(string name, string code)
    {
        var marked = Marked();
        Assert.True(marked.TryGetValue(name, out var compiled), $"ComponentOptions has no option marked <{name}>.");
        Assert.Equal(compiled.Code, code);

        var store = new Secrets();
        var accounts = new AccountRegistry(store, store);
        var account = accounts.Add("GitHub", "ghp-1").Account!;
        accounts.Add("GitLab Acme", "glpat-1");
        var option = new ComponentOptions(account.Id).Options[compiled.Index];
        return new WidgetOptionsView { DataContext = new WidgetOptionsViewModel(new Only(option), accounts) };
    }

    /// <summary>The options of <see cref="ComponentOptions"/> by their marks: where each stands in the list, and its lines as written.</summary>
    private static Dictionary<string, (int Index, string Code)> Marked()
    {
        var source = File.ReadAllText(OptionsSource).ReplaceLineEndings("\n");
        var marked = new Dictionary<string, (int, string)>();
        foreach (Match mark in Marks().Matches(source))
        {
            // As deep as the mark itself, which the page leaves away.
            var indent = mark.Groups[1].Value;
            var lines = mark.Groups[3].Value.TrimEnd('\n').Split('\n').Select(line => line.StartsWith(indent, StringComparison.Ordinal) ? line[indent.Length..] : line);
            marked.Add(mark.Groups[2].Value, (marked.Count, string.Join('\n', lines)));
        }

        return marked;
    }

    /// <summary>The examples of the page by the name of their picture: the first example after "components-name-dark.png".</summary>
    private static Dictionary<string, (string Language, string Code)> Read()
    {
        var text = File.ReadAllText(Page).ReplaceLineEndings("\n");
        var examples = new Dictionary<string, (string, string)>();
        foreach (Match picture in Pictures().Matches(text))
        {
            if (picture.Groups[2].Value != "dark")
            {
                continue;
            }

            var example = Example().Match(text, picture.Index);
            Assert.True(example.Success, $"No example follows the picture of {picture.Groups[1].Value}.");
            examples.Add(picture.Groups[1].Value, (example.Groups[1].Value, example.Groups[2].Value));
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

    [GeneratedRegex(@"```(xml|csharp)\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex(@"^\s*<[A-Za-z]+")]
    private static partial Regex FirstElement();

    [GeneratedRegex(@"Overlay\.[A-Za-z]+")]
    private static partial Regex Keys();

    // From a mark to the next one, or to the end of the list.
    [GeneratedRegex(@"^([ ]*)// <([a-z]+)>\n(.*?)(?=^[ ]*// <[a-z]+>\n|^[ ]*\];)", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex Marks();

    /// <summary>Keeps what the accounts store, so that an account has its secret.</summary>
    private sealed class Secrets : IWidgetSettingsStore, IWidgetSecretStore
    {
        private readonly Dictionary<string, object> _settings = [];
        private readonly Dictionary<string, string> _secrets = [];

        public T Load<T>(string widgetId)
            where T : class, new() => _settings.TryGetValue(widgetId, out var value) ? (T)value : new T();

        public void Save<T>(string widgetId, T settings)
            where T : class => _settings[widgetId] = settings;

        public string? Read(string key) => _secrets.GetValueOrDefault(key);

        public void Write(string key, string secret) => _secrets[key] = secret;

        public void Delete(string key) => _secrets.Remove(key);
    }

    /// <summary>The settings of a widget that has one option.</summary>
    private sealed class Only(WidgetOption option) : IWidgetSettings
    {
        public IReadOnlyList<WidgetOption> Options => [option];
    }
}
