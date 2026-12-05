using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Meerkat.Screenshots.Shots;

/// <summary>The theme itself: the controls at rest, and what only shows after somebody did something.</summary>
internal sealed class ThemeGalleryShots : IShots
{
    public IEnumerable<Shot> Shots() =>
    [
        new Shot("theme-controls", () => new ThemeGalleryView())
        {
            Width = 640,
            Prepare = window =>
            {
                ReportFonts(window);
                var view = window.GetVisualDescendants().OfType<ThemeGalleryView>().Single();
                var box = view.FindControl<TextBox>("Focused")!;
                box.Focus();
                box.SelectionStart = 9;
                box.SelectionEnd = box.Text!.Length;
                Hover(window, view.FindControl<Button>("Hovered")!);
                return Task.CompletedTask;
            },
        },
        new Shot("theme-dropdown", () => new ThemeGalleryView())
        {
            Width = 640,
            Height = 520,
            Prepare = window =>
            {
                var view = window.GetVisualDescendants().OfType<ThemeGalleryView>().Single();
                view.FindControl<ComboBox>("Combo")!.IsDropDownOpen = true;
                return Task.CompletedTask;
            },
        },
        new Shot("theme-tooltip", () => new ThemeGalleryView())
        {
            Width = 640,
            Height = 520,
            Prepare = window =>
            {
                var view = window.GetVisualDescendants().OfType<ThemeGalleryView>().Single();
                var info = view.FindControl<ContentControl>("Info")!;
                Hover(window, info);
                ToolTip.SetIsOpen(info, true);
                return Task.CompletedTask;
            },
        },
    ];

    private static void Hover(Window window, Control control)
    {
        Dispatcher.UIThread.RunJobs();
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(middle, RawInputModifiers.None);
    }

    // Says which of the fonts of the fallback chains this computer has.
    private static void ReportFonts(Window window)
    {
        foreach (var key in new[] { "Overlay.UiFont", "Overlay.MonoFont", "Overlay.IconFont" })
        {
            if (window.TryFindResource(key, out var value) && value is FontFamily family
                && FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var glyphs))
            {
                Console.WriteLine($"    {key}: {glyphs.FamilyName}");
            }
            else
            {
                Console.WriteLine($"    {key}: NOT FOUND");
            }
        }
    }
}
