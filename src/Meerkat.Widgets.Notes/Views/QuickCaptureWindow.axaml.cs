using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Meerkat.Widgets.Notes.Scratchpad;

namespace Meerkat.Widgets.Notes.Views;

/// <summary>
/// A single input line that appears above whatever the user is working on, takes a note or a task and
/// disappears again.
/// </summary>
public partial class QuickCaptureWindow : Window
{
    private readonly Func<string, CaptureKind, bool> _save;
    private CaptureKind _kind;
    private bool _isClosing;

    /// <summary>Only for the XAML loader and previewer, which want a constructor without parameters.</summary>
    public QuickCaptureWindow()
        : this(CaptureKind.QuickNote, (_, _) => false)
    {
    }

    /// <param name="save">Saves the input; returns false if it could not be saved, which keeps the window open.</param>
    public QuickCaptureWindow(CaptureKind kind, Func<string, CaptureKind, bool> save)
    {
        _kind = kind;
        _save = save;
        InitializeComponent();
        UpdateHint();
        Input.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) =>
        {
            Activate();
            Input.Focus();
        };
        Closing += (_, _) => _isClosing = true;

        // The field belongs to the moment it was called up; left behind it would only cover the screen.
        // Its own menu does not count as leaving it.
        Deactivated += (_, _) =>
        {
            if (Input.ContextFlyout is not { IsOpen: true })
            {
                CloseOnce();
            }
        };
    }

    /// <summary>Switches an open window to the other kind of entry, keeping what was typed so far.</summary>
    public void Show(CaptureKind kind)
    {
        _kind = kind;
        UpdateHint();
        Activate();
        Input.Focus();
    }

    private void OnInputChanged(object? sender, TextChangedEventArgs e) => UpdateHint();

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseOnce();
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            var text = Input.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text) || _save(text, _kind))
            {
                CloseOnce();
            }
            else
            {
                Hint.Text = "Could not be saved – see the Notes page in the panel";
                ColorHint("Overlay.Danger");
            }
        }
    }

    private void UpdateHint()
    {
        // A prefix such as "[]" turns a quick note into a task; the hint shows where the entry will go.
        var kind = QuickCapture.Parse(Input.Text ?? string.Empty, _kind)?.Kind ?? _kind;
        ColorHint("Overlay.TextMuted");
        Hint.Text = kind == CaptureKind.Task
            ? "→ Tasks"
            : "→ Quick notes · start with [] for a task";
        Glyph.Text = kind == CaptureKind.Task ? "" : "";
    }

    private void ColorHint(string brush) => Hint[!TextBlock.ForegroundProperty] = new DynamicResourceExtension(brush);

    private void CloseOnce()
    {
        if (!_isClosing)
        {
            _isClosing = true;
            Close();
        }
    }
}
