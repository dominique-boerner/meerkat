using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using Meerkat.Widgets.Notes.Storage;

namespace Meerkat.Tests.Notes;

/// <summary>A note is opened, never run.</summary>
public sealed class DesktopFilesTests : IDisposable
{
    private readonly TemporaryDirectory _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void OnWindows_TheShellDecides()
    {
        var startInfo = DesktopFiles.StartInfo("note.md", isWindows: true, isMacOS: false, searchPath: null);

        Assert.True(startInfo.UseShellExecute);
        Assert.Equal("note.md", startInfo.FileName);
    }

    [Fact]
    public void OnMacOS_TheFileIsHandedToOpen()
    {
        var startInfo = DesktopFiles.StartInfo("/notes/a b.md", isWindows: false, isMacOS: true, searchPath: null);

        Assert.False(startInfo.UseShellExecute);
        Assert.Equal("/usr/bin/open", startInfo.FileName);
        Assert.Equal(["/notes/a b.md"], startInfo.ArgumentList);
    }

    [Theory]
    [InlineData("Invoices.app")]
    [InlineData("Work/Invoices.APP")]
    public void OnMacOS_AFolderNamedLikeAnApp_IsAnApp(string folder) => Assert.True(DesktopFiles.IsApp(folder, isMacOS: true));

    [Theory]
    [InlineData("Invoices.app", false)]
    [InlineData("Invoices.app/Contents", true)]
    [InlineData("Invoices", true)]
    public void AnyOtherFolder_IsNoApp(string folder, bool isMacOS) => Assert.False(DesktopFiles.IsApp(folder, isMacOS));

    [OnLinuxFact]
    public void OnLinux_TheFileIsHandedToTheOpenerOfTheDesktop()
    {
        var opener = Path.Combine(_folder.Path, "xdg-open");
        File.WriteAllText(opener, string.Empty);

        var startInfo = DesktopFiles.StartInfo("/notes/a b.md", isWindows: false, isMacOS: false, searchPath: "relative:/nowhere:" + _folder.Path);

        Assert.False(startInfo.UseShellExecute);
        Assert.Equal(opener, startInfo.FileName);
        Assert.Equal(["/notes/a b.md"], startInfo.ArgumentList);
    }

    [OnLinuxFact]
    public void WithoutAnOpener_ItSaysSo()
    {
        var failure = Assert.Throws<Win32Exception>(() => DesktopFiles.StartInfo("/notes/a.md", isWindows: false, isMacOS: false, _folder.Path));

        Assert.Contains("xdg-open", failure.Message);
    }

    [OnLinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task ANoteWithTheExecutableBit_IsNotRun()
    {
        var ran = Path.Combine(_folder.Path, "ran");
        var seen = Path.Combine(_folder.Path, "seen");
        var note = Script("note.md", $"touch '{ran}'");
        Script("xdg-open", $"printf %s \"$1\" > '{seen}'");

        using var process = Process.Start(DesktopFiles.StartInfo(note, isWindows: false, isMacOS: false, _folder.Path))!;
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(note, File.ReadAllText(seen));
        Assert.False(File.Exists(ran));
    }

    [SupportedOSPlatform("linux")]
    private string Script(string name, string line)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllText(path, $"#!/bin/sh\n{line}\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }
}
