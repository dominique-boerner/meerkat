using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;

namespace Meerkat.Screenshots.Shots;

/// <summary>Every icon of the font in the sizes the views use, in a box as large as its em square.</summary>
internal sealed class ThemeIconShots : IShots
{
    private const string Table = "avares://Meerkat.Abstractions/Assets/Fonts/MeerkatIcons.codepoints.txt";

    public IEnumerable<Shot> Shots() => [new Shot("theme-icons", Create) { Width = 940 }];

    private static Control Create()
    {
        using var reader = new StreamReader(AssetLoader.Open(new Uri(Table)));
        var rows = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var panel = new WrapPanel();
        foreach (var row in rows)
        {
            var columns = row.Split('\t');
            var code = int.Parse(columns[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var glyph = char.ConvertFromUtf32(code);
            var line = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                Width = 305,
                Margin = new Thickness(0, 3),
            };
            foreach (var size in new[] { 9.0, 11, 15, 32 })
            {
                line.Children.Add(Icon(glyph, size));
            }

            line.Children.Add(new TextBlock
            {
                Text = $"{columns[0]} {columns[1]}\n{columns[2]}",
                FontSize = 10.5,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            });
            panel.Children.Add(line);
        }

        return panel;
    }

    private static Border Icon(string glyph, double size)
    {
        var text = new TextBlock { Text = glyph, FontSize = size };
        text.Bind(TextBlock.FontFamilyProperty, text.GetResourceObservable("Overlay.IconFont"));
        return new Border
        {
            Child = text,
            Margin = new Thickness(0, 0, 8, 0),
            BorderBrush = Brush.Parse("#40FF6B6B"),
            BorderThickness = new Thickness(size > 20 ? 1 : 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
    }
}
