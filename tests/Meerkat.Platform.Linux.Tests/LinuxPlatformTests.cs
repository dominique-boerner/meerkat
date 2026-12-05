using Meerkat.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Platform.Linux.Tests;

public sealed class LinuxPlatformTests
{
    // The shell asks for each of these when it starts; one that is missing ends the start.
    [Fact]
    public void Linux_AnswersEveryInterfaceOfThePlatform()
    {
        var services = new ServiceCollection().AddLinuxPlatform();
        var answered = services.Select(service => service.ServiceType).ToHashSet();

        var asked = typeof(IAppPaths).Assembly.GetExportedTypes()
            .Where(type => type.IsInterface)
            .Append(typeof(IWidgetSecretStore))
            .Append(typeof(IPowerStatus));

        Assert.Empty(asked.Where(type => !answered.Contains(type)).Select(type => type.Name));
    }

    [Fact]
    public async Task WhatLinuxCannotDo_SaysSoTheWayItsInterfaceHasIt()
    {
        Assert.False(new NoUpdateInstaller().IsSupported);
        Assert.Throws<NotSupportedException>(() => new NoUpdateInstaller().Install("/tmp/Meerkat"));
        Assert.False(new NoScreenCaptureExclusion().IsSupported);
        Assert.Null(new NoMonitorNames().NameAt(new PixelRectangle(0, 0, 100, 100)));
        Assert.Null(new NoPointerPosition().Current);
        Assert.True(new SystemAnimationsAlwaysOn().AreEnabled);

        var shortcuts = new NoGlobalShortcuts();
        ShortcutGesture.TryCreate("M", ShortcutModifiers.Control | ShortcutModifiers.Alt, out var gesture);
        var bindings = await shortcuts.BindAsync([new GlobalShortcut("toggle-panel", "Open or close the panel", gesture!)]);
        Assert.Equal(new ShortcutBinding("toggle-panel", null), Assert.Single(bindings));
        shortcuts.Suspend().Dispose();
    }
}
