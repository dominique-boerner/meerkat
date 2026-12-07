using Meerkat.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Meerkat.Platform.MacOS.Tests;

public sealed class MacPlatformTests
{
    // The shell asks for each of these when it starts; one that is missing ends the start. The icon in the
    // menu bar, which is optional elsewhere, is part of it here.
    [Fact]
    public void MacOS_AnswersEveryInterfaceOfThePlatform()
    {
        var services = new ServiceCollection().AddMacPlatform();
        var answered = services.Select(service => service.ServiceType).ToHashSet();

        var asked = typeof(IAppPaths).Assembly.GetExportedTypes()
            .Where(type => type.IsInterface)
            .Append(typeof(IWidgetSecretStore))
            .Append(typeof(IPowerStatus));

        Assert.Empty(asked.Where(type => !answered.Contains(type)).Select(type => type.Name));
    }

    [Fact]
    public void WhatMacOSCannotDo_SaysSoTheWayItsInterfaceHasIt()
    {
        Assert.False(new NoUpdateInstaller().IsSupported);
        Assert.Throws<NotSupportedException>(() => new NoUpdateInstaller().Install("/tmp/Meerkat"));
        Assert.False(new NoInstallationRecord().Refresh(new SemanticVersion(2, 4, 1)));
        Assert.Null(new NoMonitorNames().NameAt(new PixelRectangle(0, 0, 100, 100)));
    }
}
