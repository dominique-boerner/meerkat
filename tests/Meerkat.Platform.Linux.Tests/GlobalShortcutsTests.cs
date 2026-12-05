namespace Meerkat.Platform.Linux.Tests;

public sealed class GlobalShortcutsTests
{
    private readonly FakePortal _portal = new();

    [Theory]
    [InlineData("Ctrl+Alt+M", "CTRL+ALT+m")]
    [InlineData("Shift+Win+5", "SHIFT+LOGO+5")]
    [InlineData("Ctrl+F12", "CTRL+F12")]
    [InlineData("Alt+Space", "ALT+space")]
    [InlineData("Ctrl+PageDown", "CTRL+Next")]
    [InlineData("Ctrl+PageUp", "CTRL+Prior")]
    [InlineData("Ctrl+NumPad3", "CTRL+KP_3")]
    [InlineData("Ctrl+PrintScreen", "CTRL+Print")]
    public void Gestures_AreWrittenAsTheDesktopReadsThem(string text, string trigger)
    {
        Assert.Equal(trigger, XdgShortcutTrigger.Format(Gesture(text)));
    }

    [Theory]
    [InlineData("Ctrl+OemTilde")]
    [InlineData("Ctrl+VolumeUp")]
    public void AKeyWithoutANameThatIsSureToBeRight_IsNotWishedFor(string text)
    {
        Assert.Null(XdgShortcutTrigger.Format(Gesture(text)));
    }

    [Theory]
    [InlineData("Ctrl+Alt+M", "Ctrl+Alt+M")]
    [InlineData("Meta+Alt+M", "Alt+Win+M")]
    [InlineData("Super + F5", "Win+F5")]
    [InlineData("control+shift+space", "Ctrl+Shift+Space")]
    public void WhatTheDesktopAnswers_IsReadWhereItReadsLikeACombination(string description, string gesture)
    {
        Assert.Equal(gesture, XdgShortcutTrigger.Read(description)?.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("M")]
    [InlineData("Strg+Alt+M")]
    [InlineData("Ctrl+Alt+Bild ab")]
    [InlineData("<Control><Alt>m")]
    public void WhatTheDesktopAnswers_IsNotGuessedAt(string description)
    {
        Assert.Null(XdgShortcutTrigger.Read(description));
    }

    [Fact]
    public async Task Binding_AsksForThePreferredKeys_AndTellsWhatTheDesktopBound()
    {
        var prepared = 0;
        await using var shortcuts = new PortalGlobalShortcuts(_portal, () => prepared++);
        _portal.Answer = wanted =>
        [
            new PortalBinding("toggle-panel", "Meta+M"),
            new PortalBinding("search", "Strg+Alt+K"),
            new PortalBinding("unassigned", string.Empty),
        ];

        var bindings = await shortcuts.BindAsync(
        [
            new GlobalShortcut("toggle-panel", "Panel", Gesture("Ctrl+Alt+M")),
            new GlobalShortcut("search", "Search", Gesture("Ctrl+Alt+K")),
            new GlobalShortcut("unassigned", "Nothing", Gesture("Ctrl+Alt+U")),
            new GlobalShortcut("refused", "Refused", Gesture("Ctrl+OemTilde")),
        ]);

        Assert.Equal(1, prepared);
        Assert.Equal(
            [
                new PortalShortcut("toggle-panel", "Panel", "CTRL+ALT+m"),
                new PortalShortcut("search", "Search", "CTRL+ALT+k"),
                new PortalShortcut("unassigned", "Nothing", "CTRL+ALT+u"),
                new PortalShortcut("refused", "Refused", null),
            ],
            Assert.Single(_portal.Bound));

        // The keys of the desktop where it names them, those asked for where its text is not read, and
        // none where it bound none.
        Assert.Equal(
            [
                new ShortcutBinding("toggle-panel", Gesture("Win+M")),
                new ShortcutBinding("search", Gesture("Ctrl+Alt+K")),
                new ShortcutBinding("unassigned", null),
                new ShortcutBinding("refused", null),
            ],
            bindings);
    }

    [Fact]
    public async Task TheSameShortcuts_AreNotBoundTwice()
    {
        var prepared = 0;
        await using var shortcuts = new PortalGlobalShortcuts(_portal, () => prepared++);

        var first = await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"));
        var second = await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"));
        await shortcuts.BindAsync(Wanted("Ctrl+Alt+P"));

        Assert.Equal(first, second);
        Assert.Equal(2, _portal.Bound.Count);
        Assert.Equal(1, prepared);
    }

    [Fact]
    public async Task ADesktopWithoutThePortal_BindsNothing_IsToldOnce_AndIsAskedAgainNextTime()
    {
        var log = new List<string>();
        await using var shortcuts = new PortalGlobalShortcuts(_portal, log: log.Add);
        _portal.Failure = "No such portal";

        var bindings = await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"));
        await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"));

        Assert.Equal(new ShortcutBinding("toggle-panel", null), Assert.Single(bindings));
        Assert.Equal(["No such portal"], log);

        _portal.Failure = null;
        Assert.Equal(Gesture("Ctrl+Alt+M"), Assert.Single(await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"))).Gesture);
    }

    [Fact]
    public async Task AUserWhoRefuses_LeavesTheShortcutsUnbound()
    {
        await using var shortcuts = new PortalGlobalShortcuts(_portal);
        await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"));
        _portal.RefusesToBind = true;

        Assert.Null(Assert.Single(await shortcuts.BindAsync(Wanted("Ctrl+Alt+P"))).Gesture);
    }

    [Fact]
    public async Task ADesktopEntryThatCannotBeWritten_DoesNotKeepTheShortcutsFromBeingAskedFor()
    {
        var log = new List<string>();
        await using var shortcuts = new PortalGlobalShortcuts(_portal, () => throw new UnauthorizedAccessException("read-only"), log.Add);

        Assert.NotNull(Assert.Single(await shortcuts.BindAsync(Wanted("Ctrl+Alt+M"))).Gesture);
        Assert.Contains("read-only", Assert.Single(log));
    }

    [Fact]
    public async Task ThroughThePortal_TheDesktopDecidesAboutTheKeys()
    {
        await using var shortcuts = new PortalGlobalShortcuts(_portal);

        Assert.Equal(ShortcutAssignment.BySystem, shortcuts.Assignment);
    }

    [Fact]
    public async Task APress_ReachesMeerkat_UntilItIsDisposed()
    {
        var shortcuts = new PortalGlobalShortcuts(_portal);
        var pressed = new List<string>();
        shortcuts.Activated += (_, e) => pressed.Add(e.Id);

        _portal.Press("toggle-panel");
        Assert.Equal(["toggle-panel"], pressed);

        shortcuts.Suspend().Dispose();
        shortcuts.Dispose();
        shortcuts.Dispose();
        _portal.Press("toggle-panel");

        Assert.Single(pressed);
        Assert.Equal(1, _portal.Disposed);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => shortcuts.BindAsync(Wanted("Ctrl+Alt+M")));
    }

    [Fact]
    public async Task ABusThatIsNotThere_IsAPortalThatIsNotThere()
    {
        await using var portal = new DBusShortcutsPortal(LinuxApplication.Id, "unix:path=/nonexistent/meerkat-test-bus");

        await Assert.ThrowsAsync<PortalException>(() => portal.ConnectAsync(CancellationToken.None));
        await Assert.ThrowsAsync<PortalException>(() => portal.BindAsync([], CancellationToken.None));
    }

    private static ShortcutGesture Gesture(string text)
    {
        Assert.True(ShortcutGesture.TryParse(text, out var gesture));
        return gesture;
    }

    private static GlobalShortcut[] Wanted(string gesture) => [new("toggle-panel", "Panel", Gesture(gesture))];

    private sealed class FakePortal : IShortcutsPortal
    {
        public event EventHandler<string>? Activated;

        public string? Failure { get; set; }

        public bool RefusesToBind { get; set; }

        public int Disposed { get; private set; }

        public List<IReadOnlyList<PortalShortcut>> Bound { get; } = [];

        // By default the desktop binds what was wished for, and says so in words Meerkat reads.
        public Func<IReadOnlyList<PortalShortcut>, IReadOnlyList<PortalBinding>> Answer { get; set; } = wanted =>
            [.. wanted.Select(shortcut => new PortalBinding(shortcut.Id, (shortcut.PreferredTrigger ?? string.Empty).Replace("LOGO", "Meta", StringComparison.Ordinal)))];

        public Task ConnectAsync(CancellationToken cancellationToken) =>
            Failure is null ? Task.CompletedTask : Task.FromException(new PortalException(Failure));

        public Task<IReadOnlyList<PortalBinding>> BindAsync(IReadOnlyList<PortalShortcut> shortcuts, CancellationToken cancellationToken)
        {
            if (RefusesToBind)
            {
                return Task.FromException<IReadOnlyList<PortalBinding>>(new PortalException("The request for global shortcuts was cancelled."));
            }

            Bound.Add(shortcuts);
            return Task.FromResult(Answer(shortcuts));
        }

        public ValueTask DisposeAsync()
        {
            Disposed++;
            return ValueTask.CompletedTask;
        }

        public void Press(string id) => Activated?.Invoke(this, id);
    }
}
