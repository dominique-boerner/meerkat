using Avalonia;
using Avalonia.Controls;
using Meerkat.App.Interop;
using Meerkat.App.Startup;
using Meerkat.Platform.Hotkeys;

namespace Meerkat.App.Linux.Tests;

internal sealed class FakeWindowSystem : IWindowSystem
{
    public List<(Window Window, OverlayWindowKind Kind)> Configured { get; } = [];

    public List<Window> Activated { get; } = [];

    public Dictionary<Window, IReadOnlyList<PixelRect>?> Clickable { get; } = [];

    public PixelPoint? Pointer { get; set; }

    public void Configure(Window window, OverlayWindowKind kind) => Configured.Add((window, kind));

    public void Activate(Window window) => Activated.Add(window);

    public PixelPoint? GetPointerPosition() => Pointer;

    public void SetClickableArea(Window window, IReadOnlyList<PixelRect>? rectangles) => Clickable[window] = rectangles;
}

internal sealed class FakeShortcuts : IGlobalShortcuts
{
    public event EventHandler<string>? Activated;

    public event EventHandler? BindingsChanged;

    public List<IReadOnlyList<GlobalShortcut>> Requests { get; } = [];

    /// <summary>Set to make a request wait, like a desktop that asks the user.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>The keys the desktop gives, by id; what is not listed gets none.</summary>
    public Dictionary<string, string> Triggers { get; } = [];

    public string? Problem { get; set; }

    public IReadOnlyList<BoundShortcut> Bindings { get; private set; } = [];

    public bool CanConfigure { get; set; }

    public int Configurations { get; private set; }

    public bool IsDisposed { get; private set; }

    public async Task<ShortcutBindingResult> BindAsync(IReadOnlyList<GlobalShortcut> shortcuts, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add(shortcuts);
        }

        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        Bindings = Problem is null
            ? [.. shortcuts.Select(shortcut => new BoundShortcut(shortcut.Id, Triggers.GetValueOrDefault(shortcut.Id, string.Empty)))]
            : [];
        return new ShortcutBindingResult(Bindings, Problem);
    }

    public Task<bool> ConfigureAsync(CancellationToken cancellationToken)
    {
        Configurations++;
        return Task.FromResult(true);
    }

    public void Press(string id) => Activated?.Invoke(this, id);

    public void Change() => BindingsChanged?.Invoke(this, EventArgs.Empty);

    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        return ValueTask.CompletedTask;
    }
}

internal sealed class FakeAutostartSwitch : IAutostart
{
    public bool IsEnabled { get; private set; }

    public void SetEnabled(bool isEnabled) => IsEnabled = isEnabled;
}

internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("meerkat-app-").FullName;

    public string Combine(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
