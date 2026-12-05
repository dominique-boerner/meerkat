using Meerkat.Platform;
using Meerkat.Platform.Startup;

namespace Meerkat.Linux.Tests.Platform;

/// <summary>The desktop entries: the autostart and the one of the start menu.</summary>
public sealed class StartupEntryTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    private string EntryName => LinuxApplication.Id + ".desktop";

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Autostart_IsAnEntryThatIsWrittenAndRemoved()
    {
        var autostart = new XdgAutostart("/opt/meerkat/Meerkat", _directory.File("autostart"));
        var file = _directory.File($"autostart/{EntryName}");
        Assert.False(autostart.IsEnabled);

        autostart.SetEnabled(true);

        Assert.True(autostart.IsEnabled);
        Assert.Contains("Exec=\"/opt/meerkat/Meerkat\"\n", File.ReadAllText(file));

        autostart.SetEnabled(false);
        autostart.SetEnabled(false);
        Assert.False(autostart.IsEnabled);
        Assert.False(File.Exists(file));
    }

    [Theory]
    [InlineData("Hidden=true")]
    [InlineData("X-GNOME-Autostart-enabled=false")]
    public void Autostart_ThatTheDesktopSwitchedOff_IsOff(string mark)
    {
        var autostart = new XdgAutostart("/opt/meerkat/Meerkat", _directory.Path);
        autostart.SetEnabled(true);

        File.AppendAllText(_directory.File(EntryName), mark + "\n");

        Assert.False(autostart.IsEnabled);
        autostart.SetEnabled(true);
        Assert.True(autostart.IsEnabled);
    }

    [Theory]
    [InlineData("/home/a b/Meerkat", "\"/home/a b/Meerkat\"")]
    [InlineData("/tmp/100%/Meerkat", "\"/tmp/100%%/Meerkat\"")]
    [InlineData("/tmp/$HOME/Meerkat", @"""/tmp/\\$HOME/Meerkat""")]
    [InlineData(@"/tmp/a\b/Meerkat", @"""/tmp/a\\\\b/Meerkat""")]
    public void TheProgram_IsQuotedAsTheSpecificationAsks(string path, string expected) =>
        Assert.Equal(expected, DesktopEntry.QuoteExec(path));

    [Fact]
    public void TheEntryOfTheStartMenu_OffersEveryCommandForAShortcut()
    {
        var entry = DesktopEntry.ForApplication("/opt/Meerkat", "/opt/meerkat.png");

        Assert.Contains("Actions=toggle;search;visibility;capture-note;capture-task;quit;\n", entry);
        Assert.Contains("[Desktop Action capture-task]\nName=New task\nExec=\"/opt/Meerkat\" capture-task\n", entry);
        Assert.Contains("Icon=/opt/meerkat.png\n", entry);
    }

    [Fact]
    public void Installing_KeepsWhatAPackageOrTheUserPutThere()
    {
        var data = _directory.File("data");
        var system = _directory.File("system");
        var own = Path.Combine(data, "applications", EntryName);

        DesktopEntry.Install("/old/Meerkat", dataHome: data, systemDataDirectories: [system]);
        DesktopEntry.Install("/new/Meerkat", dataHome: data, systemDataDirectories: [system]);
        Assert.Contains("\"/new/Meerkat\"", File.ReadAllText(own));

        File.WriteAllText(own, "[Desktop Entry]\nName=Mine\n");
        DesktopEntry.Install("/new/Meerkat", dataHome: data, systemDataDirectories: [system]);
        Assert.Equal("[Desktop Entry]\nName=Mine\n", File.ReadAllText(own));

        File.Delete(own);
        Directory.CreateDirectory(Path.Combine(system, "applications"));
        File.WriteAllText(Path.Combine(system, "applications", EntryName), "[Desktop Entry]\n");
        DesktopEntry.Install("/new/Meerkat", dataHome: data, systemDataDirectories: [system]);
        Assert.False(File.Exists(own));
    }
}
