using System.Runtime.Versioning;

namespace Meerkat.Views.Tests;

[SupportedOSPlatform("linux")]
public sealed class ProgramTests
{
    // The dialog of the desktop portal is not a window of Meerkat and can open behind the ones that are.
    // Without GTK it is the only one there is.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void OnLinux_AFileIsAskedForWithAWindowOfMeerkatItselfWhereThatCanBe(bool hasGtk, bool asksThePortal) =>
        Assert.Equal(asksThePortal, Meerkat.App.Program.X11Options(hasGtk).UseDBusFilePicker);
}
