using Meerkat.App.Hotkeys;
using Meerkat.Platform.Hotkeys;

namespace Meerkat.Linux.Tests.Platform;

public sealed class GlobalShortcutsTests
{
    private readonly FakePortal _portal = new();

    [Theory]
    [InlineData("Ctrl+Alt+M", "CTRL+ALT+m")]
    [InlineData("Shift+Win+5", "SHIFT+LOGO+5")]
    [InlineData("Ctrl+F12", "CTRL+F12")]
    [InlineData("Alt+Space", "ALT+space")]
    [InlineData("Ctrl+PageDown", "CTRL+Next")]
    [InlineData("Ctrl+NumPad3", "CTRL+KP_3")]
    public void Gestures_AreWrittenAsTheDesktopReadsThem(string text, string trigger)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(trigger, XdgShortcutTrigger.Format(gesture));
    }

    [Fact]
    public void AKeyThatDependsOnTheLayout_IsNotWishedFor()
    {
        Assert.True(HotkeyGesture.TryParse("Ctrl+OemTilde", out var gesture));
        Assert.Null(XdgShortcutTrigger.Format(gesture));
    }

    [Fact]
    public async Task Binding_AsksForThePreferredKeysAndTellsWhichAreAssigned()
    {
        await using var shortcuts = new PortalGlobalShortcuts(_portal);
        _portal.Version = 2;

        var result = await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"), CancellationToken.None);

        Assert.True(result.IsAvailable);
        Assert.Equal(
            [new PortalShortcut("toggle-panel", "Panel", "CTRL+ALT+m"), new PortalShortcut("notes/new-task", "Task", null)],
            Assert.Single(_portal.Bound));
        Assert.Equal(["toggle-panel", "notes/new-task"], shortcuts.Bindings.Select(binding => binding.Id));
        Assert.True(shortcuts.CanConfigure);
        Assert.True(await shortcuts.ConfigureAsync(CancellationToken.None));
    }

    [Fact]
    public async Task TheSameHotkeys_AreNotBoundTwice()
    {
        await using var shortcuts = new PortalGlobalShortcuts(_portal);

        await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"), CancellationToken.None);
        await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"), CancellationToken.None);
        await shortcuts.BindAsync(Wanted("Ctrl+Alt+P"), CancellationToken.None);

        Assert.Equal(2, _portal.Bound.Count);

        // The first version of the portal cannot show the settings.
        Assert.False(shortcuts.CanConfigure);
        Assert.False(await shortcuts.ConfigureAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ADesktopWithoutThePortal_IsReportedAndAskedAgainNextTime()
    {
        await using var shortcuts = new PortalGlobalShortcuts(_portal);
        _portal.Failure = "No such portal";

        var result = await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"), CancellationToken.None);

        Assert.Equal((false, "No such portal"), (result.IsAvailable, result.Problem));
        Assert.Empty(result.Bindings);

        _portal.Failure = null;
        Assert.True((await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"), CancellationToken.None)).IsAvailable);
    }

    [Fact]
    public async Task PressesAndChangesOfTheDesktop_ReachTheApplication()
    {
        var shortcuts = new PortalGlobalShortcuts(_portal);
        var pressed = new List<string>();
        var changes = 0;
        shortcuts.Activated += (_, id) => pressed.Add(id);
        shortcuts.BindingsChanged += (_, _) => changes++;

        _portal.Press("toggle-panel");
        _portal.Change(new BoundShortcut("toggle-panel", "Meta+M"));

        Assert.Equal(["toggle-panel"], pressed);
        Assert.Equal(1, changes);
        Assert.Equal("Meta+M", Assert.Single(shortcuts.Bindings).TriggerText);

        await shortcuts.DisposeAsync();
        _portal.Press("toggle-panel");
        Assert.Single(pressed);
        Assert.True(_portal.IsDisposed);
    }

    private static GlobalShortcut[] Wanted(string gesture)
    {
        Assert.True(HotkeyGesture.TryParse(gesture, out var parsed));
        return [new("toggle-panel", "Panel", parsed), new("notes/new-task", "Task", null)];
    }

    private sealed class FakePortal : IShortcutsPortal
    {
        public event EventHandler<string>? Activated;

        public event EventHandler<IReadOnlyList<BoundShortcut>>? ShortcutsChanged;

        public uint Version { get; set; } = 1;

        public string? Failure { get; set; }

        public bool IsDisposed { get; private set; }

        public List<IReadOnlyList<PortalShortcut>> Bound { get; } = [];

        public Task<uint> ConnectAsync(CancellationToken cancellationToken) =>
            Failure is null ? Task.FromResult(Version) : Task.FromException<uint>(new PortalException(Failure));

        public Task<IReadOnlyList<BoundShortcut>> BindAsync(IReadOnlyList<PortalShortcut> shortcuts, CancellationToken cancellationToken)
        {
            Bound.Add(shortcuts);
            return Task.FromResult<IReadOnlyList<BoundShortcut>>([.. shortcuts.Select(shortcut => new BoundShortcut(shortcut.Id, string.Empty))]);
        }

        public Task ConfigureAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return ValueTask.CompletedTask;
        }

        public void Press(string id) => Activated?.Invoke(this, id);

        public void Change(params BoundShortcut[] bindings) => ShortcutsChanged?.Invoke(this, bindings);
    }
}
