using System.Runtime.InteropServices;

namespace Meerkat.Platform.Windows.Tests;

/// <summary>
/// Against the real Windows. The combinations are ones nobody presses, as they are taken from every
/// program on this computer while a test runs.
/// </summary>
[Collection(nameof(WindowsGlobalShortcutsTests))]
public sealed class WindowsGlobalShortcutsTests : IDisposable
{
    private static readonly ShortcutGesture First = Parse("Ctrl+Alt+Shift+Win+F23");
    private static readonly ShortcutGesture Second = Parse("Ctrl+Alt+Shift+Win+F24");

    private readonly WindowsGlobalShortcuts _shortcuts = new();
    private readonly WindowsGlobalShortcuts _otherProgram = new();
    private readonly List<string> _activated = [];

    public WindowsGlobalShortcutsTests() => _shortcuts.Activated += (_, e) => _activated.Add(e.Id);

    public void Dispose()
    {
        _shortcuts.Dispose();
        _otherProgram.Dispose();
    }

    [Fact]
    public void OnWindows_MeerkatTakesTheKeysItself() =>
        Assert.Equal(ShortcutAssignment.ByApplication, _shortcuts.Assignment);

    [Fact]
    public async Task AShortcut_GetsTheCombinationThatWasAskedFor()
    {
        var bindings = await _shortcuts.BindAsync([new GlobalShortcut("one", "One", First), new GlobalShortcut("two", "Two", Second)]);

        Assert.Equal([new ShortcutBinding("one", First), new ShortcutBinding("two", Second)], bindings);
    }

    [Fact]
    public async Task ACombinationThatIsTaken_LeavesTheShortcutWithoutOne()
    {
        await _otherProgram.BindAsync([new GlobalShortcut("theirs", "Theirs", First)]);

        var bindings = await _shortcuts.BindAsync([new GlobalShortcut("one", "One", First), new GlobalShortcut("two", "Two", Second)]);

        Assert.Equal([new ShortcutBinding("one", null), new ShortcutBinding("two", Second)], bindings);
    }

    [Fact]
    public async Task Binding_ReplacesWhatWasBoundBefore()
    {
        await _shortcuts.BindAsync([new GlobalShortcut("one", "One", First)]);
        await _shortcuts.BindAsync([new GlobalShortcut("two", "Two", Second)]);

        // What is no longer held is free for others.
        var theirs = await _otherProgram.BindAsync([new GlobalShortcut("theirs", "Theirs", First)]);
        Assert.Equal(First, Assert.Single(theirs).Gesture);
    }

    [Fact]
    public async Task APress_NamesTheShortcut()
    {
        await _shortcuts.BindAsync([new GlobalShortcut("one", "One", First), new GlobalShortcut("two", "Two", Second)]);

        Press(_shortcuts, number: 2);
        Press(_shortcuts, number: 7);

        Assert.Equal(["two"], _activated);
    }

    [Fact]
    public async Task WhileSuspended_TheCombinationsAreFree_AndTakenAgainAfterwards()
    {
        await _shortcuts.BindAsync([new GlobalShortcut("one", "One", First)]);

        using (_shortcuts.Suspend())
        {
            var theirs = await _otherProgram.BindAsync([new GlobalShortcut("theirs", "Theirs", First)]);
            Assert.Equal(First, Assert.Single(theirs).Gesture);
            await _otherProgram.BindAsync([]);
        }

        var refused = await _otherProgram.BindAsync([new GlobalShortcut("theirs", "Theirs", First)]);
        Assert.Null(Assert.Single(refused).Gesture);
    }

    // The settings store a new combination while the field that recorded it still holds the suspension.
    [Fact]
    public async Task WhatIsBoundWhileSuspended_IsTakenWhenTheSuspensionEnds()
    {
        var suspension = _shortcuts.Suspend();
        var bindings = await _shortcuts.BindAsync([new GlobalShortcut("one", "One", First)]);
        Assert.Equal(First, Assert.Single(bindings).Gesture);

        var theirs = await _otherProgram.BindAsync([new GlobalShortcut("theirs", "Theirs", First)]);
        Assert.Equal(First, Assert.Single(theirs).Gesture);
        await _otherProgram.BindAsync([]);

        suspension.Dispose();

        var refused = await _otherProgram.BindAsync([new GlobalShortcut("theirs", "Theirs", First)]);
        Assert.Null(Assert.Single(refused).Gesture);
    }

    [Fact]
    public void EveryKey_HasACodeInWindows()
    {
        Assert.All(ShortcutKeys.All, key => Assert.NotEqual(0u, VirtualKeys.Of(key)));
    }

    // Windows tells of a press by a message to the window; sending it reaches the window at once.
    private static void Press(WindowsGlobalShortcuts shortcuts, int number) =>
        SendMessage(shortcuts.WindowHandle, WindowsGlobalShortcuts.WmHotkey, number, IntPtr.Zero);

    private static ShortcutGesture Parse(string text) =>
        ShortcutGesture.TryParse(text, out var gesture) ? gesture : throw new FormatException(text);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
