using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Meerkat.Views.Tests;

/// <summary>
/// The icon font only has the icons Meerkat names. A code point it does not have shows nothing, and
/// nobody is told, so the sources are read for what they name.
/// </summary>
public partial class IconFontTests
{
    private static readonly string Root = FindRoot();

    [Fact]
    public Task Font_HasEveryIconItsListNames() => Headless.Run(() =>
    {
        var list = Path.Combine(Root, "src", "Meerkat.Abstractions", "Assets", "Fonts", "MeerkatIcons.codepoints.txt");
        var listed = File.ReadLines(list)
            .Where(line => line.Length > 0)
            .Select(line => int.Parse(line.Split('\t')[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .ToList();

        Assert.NotEmpty(listed);
        // The check itself: a code point of the same area that has no icon is told.
        Assert.Equal(["E000"], Missing([0xE000]));
        Assert.Empty(Missing(listed));
    });

    [Fact]
    public Task Font_HasEveryIconTheSourcesName() => Headless.Run(() =>
    {
        var named = new SortedSet<int>();
        foreach (var folder in new[] { "src", "samples", "templates", "docs" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, folder), "*", SearchOption.AllDirectories))
            {
                if (!IsSource(file))
                {
                    continue;
                }

                foreach (Match match in Glyph().Matches(File.ReadAllText(file)))
                {
                    named.Add(match.Groups[1].Success
                        ? int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                        : match.Value[0]);
                }
            }
        }

        Assert.NotEmpty(named);
        Assert.Empty(Missing(named));
    });

    private static List<string> Missing(IEnumerable<int> codePoints)
    {
        var family = (FontFamily)Application.Current!.FindResource("Overlay.IconFont")!;
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var font), "The icon font was not found.");
        return codePoints
            .Where(codePoint => !font.CharacterToGlyphMap.TryGetGlyph(codePoint, out _))
            .Select(codePoint => codePoint.ToString("X4", CultureInfo.InvariantCulture))
            .ToList();
    }

    private static bool IsSource(string file)
    {
        var separator = Path.DirectorySeparatorChar;
        if (file.Contains($"{separator}bin{separator}", StringComparison.Ordinal) || file.Contains($"{separator}obj{separator}", StringComparison.Ordinal))
        {
            return false;
        }

        return Path.GetExtension(file) is ".cs" or ".xaml" or ".axaml" or ".md";
    }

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

    // The private use area the icons of Segoe lie in: written as in C# or as in XAML, or the character itself.
    [GeneratedRegex(@"(?:\\u|&#x)([EF][0-9A-Fa-f]{3})|[\uE000-\uF8FF]")]
    private static partial Regex Glyph();
}
