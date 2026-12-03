using Meerkat.App.Hotkeys;

namespace Meerkat.App.Linux.Tests;

public sealed class HotkeyServiceTests : IDisposable
{
    private readonly FakeShortcuts _desktop = new();
    private readonly HotkeyService _hotkeys;
    private readonly SemaphoreSlim _changed = new(0);
    private readonly List<string> _pressed = [];

    public HotkeyServiceTests()
    {
        _hotkeys = new HotkeyService(_desktop, errorLog: null, action => action());
        _hotkeys.Changed += (_, _) => _changed.Release();
    }

    public void Dispose()
    {
        _hotkeys.Dispose();
        _changed.Dispose();
    }

    [Fact]
    public async Task TheDesktop_IsAskedForTheHotkeysAndSaysWhichKeysTheyGot()
    {
        _desktop.Triggers["toggle"] = "Meta+M";

        _hotkeys.Apply([Registration("toggle", "Ctrl+Alt+M"), Registration("search", "nonsense")]);
        await AnsweredAsync();

        var asked = Assert.Single(_desktop.Requests);
        Assert.Equal("Ctrl+Alt+M", asked[0].PreferredGesture?.ToString());
        Assert.Null(asked[1].PreferredGesture);
        Assert.Equal("Meta+M", _hotkeys.TriggerText("toggle"));
        Assert.Equal(string.Empty, _hotkeys.TriggerText("search"));
        Assert.Null(_hotkeys.Problem);
        Assert.True(_hotkeys.IsAnswered);
    }

    [Fact]
    public async Task APressedHotkey_RunsItsHandlerUnlessOneIsBeingRecorded()
    {
        _hotkeys.Apply([Registration("toggle", "Ctrl+Alt+M")]);
        await AnsweredAsync();

        _desktop.Press("toggle");
        using (_hotkeys.Suspend())
        {
            _desktop.Press("toggle");
        }

        _desktop.Press("unknown");
        _desktop.Press("toggle");

        Assert.Equal(["toggle", "toggle"], _pressed);
    }

    [Fact]
    public async Task TheSameHotkeys_AreNotAskedForAgain()
    {
        _hotkeys.Apply([Registration("toggle", "Ctrl+Alt+M")]);
        await AnsweredAsync();

        _hotkeys.Apply([Registration("toggle", "Ctrl+Alt+M")]);

        Assert.Single(_desktop.Requests);
    }

    [Fact]
    public async Task WhileTheDesktopAsksTheUser_OnlyTheLatestRequestFollows()
    {
        _desktop.Gate = new TaskCompletionSource();
        _hotkeys.Apply([Registration("one", "Ctrl+Alt+A")]);
        SpinWait.SpinUntil(() => _desktop.Requests.Count == 1, TimeSpan.FromSeconds(5));

        _hotkeys.Apply([Registration("two", "Ctrl+Alt+B")]);
        _hotkeys.Apply([Registration("three", "Ctrl+Alt+C")]);
        _desktop.Gate.SetResult();
        await AnsweredAsync();

        Assert.Equal(["one", "three"], _desktop.Requests.Select(request => request[0].Id));
    }

    [Fact]
    public async Task ADesktopWithoutHotkeys_IsReported()
    {
        _desktop.Problem = "no portal";

        _hotkeys.Apply([Registration("toggle", "Ctrl+Alt+M")]);
        await AnsweredAsync();

        Assert.Equal("no portal", _hotkeys.Problem);
    }

    [Fact]
    public async Task TheDesktop_IsHeardOnChangesAndItsSettingsCanBeOpened()
    {
        _desktop.Change();
        await AnsweredAsync();

        Assert.True(await _hotkeys.ConfigureAsync());
        Assert.Equal(1, _desktop.Configurations);
    }

    [Fact]
    public void Quitting_DoesNotWaitForADesktopThatStillAsks()
    {
        _desktop.Gate = new TaskCompletionSource();
        _hotkeys.Apply([Registration("toggle", "Ctrl+Alt+M")]);

        _hotkeys.Dispose();

        Assert.True(_desktop.IsDisposed);
    }

    private HotkeyRegistration Registration(string id, string gesture) => new(id, id, gesture, () => _pressed.Add(id));

    private async Task AnsweredAsync() => Assert.True(await _changed.WaitAsync(TimeSpan.FromSeconds(5)));
}
