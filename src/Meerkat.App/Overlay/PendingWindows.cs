using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Meerkat.App.Actions;

namespace Meerkat.App.Overlay
{
    /// <summary>
    /// Stands in for a window of the shell that is not ported to Avalonia yet, so that the shell can open
    /// and close it as it will the real one. Each is replaced by the window whose name it has.
    /// </summary>
    public abstract class PendingWindow : Window
    {
        protected PendingWindow(string name)
        {
            Title = $"Meerkat – {name}";
            Width = 420;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = new TextBlock
            {
                Text = $"{name} is not ported to Avalonia yet.",
                Margin = new Thickness(24),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
            };
            this[!BackgroundProperty] = this.GetResourceObservable("Overlay.SurfaceSolid").ToBinding();
        }
    }

    /// <summary>The panel with the pages of the widgets.</summary>
    public sealed class PanelWindow : PendingWindow
    {
        public PanelWindow()
            : base("The panel")
        {
            Topmost = true;
            ShowInTaskbar = false;
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Dismissed?.Invoke(this, EventArgs.Empty);
                }
            };
        }

        /// <summary>Raised when the user asked to close the panel.</summary>
        public event EventHandler? Dismissed;

#pragma warning disable CS0067 // Raised by the real panel, which can be resized.
        public event EventHandler<double?>? WidthRequested;

        public event EventHandler? WidthCommitted;
#pragma warning restore CS0067

        public void MoveToBounds(PixelRect bounds) => Position = bounds.Position;

        public void Open() => Show();

        public void Dismiss(bool animated) => Hide();
    }
}

namespace Meerkat.App.SettingsUi
{
    /// <summary>The settings.</summary>
    public sealed class SettingsWindow : Overlay.PendingWindow
    {
        public SettingsWindow()
            : base("The settings window")
        {
        }
    }
}

namespace Meerkat.App.Actions
{
    /// <summary>The search for what the widgets offer to do.</summary>
    public sealed class ActionPaletteWindow : Overlay.PendingWindow
    {
        public ActionPaletteWindow(ActionPaletteViewModel viewModel)
            : base("The action search")
        {
            DataContext = viewModel;
        }
    }
}
