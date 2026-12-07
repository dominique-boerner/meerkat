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

        // The icon in the menu bar is asked for only where there is one, as on macOS.
        var asked = typeof(IAppPaths).Assembly.GetExportedTypes()
            .Where(type => type.IsInterface && type != typeof(IMenuBarIcon))
            .Append(typeof(IWidgetSecretStore))
            .Append(typeof(IPowerStatus));

        Assert.Empty(asked.Where(type => !answered.Contains(type)).Select(type => type.Name));
    }

    [Fact]
    public void WhatLinuxCannotDo_SaysSoTheWayItsInterfaceHasIt()
    {
        Assert.False(new NoUpdateInstaller().IsSupported);
        Assert.Throws<NotSupportedException>(() => new NoUpdateInstaller().Install("/tmp/Meerkat"));
        Assert.False(new NoScreenCaptureExclusion().IsSupported);
        Assert.Null(new NoMonitorNames().NameAt(new PixelRectangle(0, 0, 100, 100)));
        Assert.Null(new NoPointerPosition().Current);
        Assert.True(new SystemAnimationsAlwaysOn().AreEnabled);
    }
}
