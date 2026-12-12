using System.Formats.Tar;
using System.IO.Compression;

namespace Meerkat.Platform.Linux.Tests;

public sealed class ArchiveInstallerTests : IDisposable
{
    private const string Folder = "Meerkat-2.11.0-linux-x64";

    private readonly TemporaryDirectory _directory = new();
    private readonly string _program;

    public ArchiveInstallerTests()
    {
        _program = _directory.File("Meerkat");
        File.WriteAllText(_program, "old program");
        File.WriteAllText(_directory.File("LICENSE"), "old license");
    }

    public void Dispose() => _directory.Dispose();

    private ArchiveInstaller Installer(bool isReleaseArchive = true, bool writable = true) => new(_program, isReleaseArchive, _ => writable);

    [Fact]
    public void OnlyTheProgramOfARelease_InAFolderTheUserMayWriteTo_ReplacesItself()
    {
        Assert.True(Installer().IsSupported);
        Assert.True(Installer().InstallsRelease);
        Assert.False(Installer(isReleaseArchive: false).IsSupported);
        Assert.False(new ArchiveInstaller(null, isReleaseArchive: true).IsSupported);

        // Where a package manager put it, such as /usr/bin: Meerkat does not ask for root.
        Assert.False(Installer(writable: false).IsSupported);
        Assert.Throws<InvalidOperationException>(() => Installer(writable: false).Install(Archive(($"{Folder}/Meerkat", "new program"))));
    }

    [Fact]
    public void TheProgramOfTheArchive_TakesThePlaceOfTheOneThatRuns_AndTheTextsBesideItToo()
    {
        var archive = Archive(($"{Folder}/Meerkat", "new program"), ($"{Folder}/LICENSE", "new license"), ($"{Folder}/README.md", "new readme"));

        Installer().Install(archive);

        Assert.Equal("new program", File.ReadAllText(_program));
        Assert.Equal("new license", File.ReadAllText(_directory.File("LICENSE")));

        // There was no README beside the program, so none is put there.
        Assert.Equal(["LICENSE", "Meerkat"], Directory.GetFiles(_directory.Path).Select(Path.GetFileName).Where(name => !name!.EndsWith(".tar.gz", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    // The rights are those of a program, whatever the archive says: asked of the real file system.
    [Fact]
    public void TheNewProgram_CanBeStarted()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Installer().Install(Archive(mode: UnixFileMode.UserRead | UnixFileMode.UserWrite, ($"{Folder}/Meerkat", "#!/bin/sh\nexit 0\n")));

        var mode = File.GetUnixFileMode(_program);
        Assert.True(mode.HasFlag(UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute), mode.ToString());
        Assert.False(mode.HasFlag(UnixFileMode.GroupWrite) || mode.HasFlag(UnixFileMode.OtherWrite), mode.ToString());
    }

    [Theory]
    [InlineData("../../Meerkat")]
    [InlineData("/usr/bin/Meerkat")]
    [InlineData("Meerkat")]
    public void WhereTheArchiveSaysAFileGoes_IsNotAsked(string name)
    {
        Installer().Install(Archive((name, "new program")));

        Assert.Equal("new program", File.ReadAllText(_program));
        Assert.Equal(["LICENSE", "Meerkat"], Directory.GetFiles(_directory.Path).Select(Path.GetFileName).Where(file => !file!.EndsWith(".tar.gz", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnArchiveWithoutTheProgram_OrOneThatIsNone_LeavesEverythingAsItIs()
    {
        var withoutProgram = Archive(($"{Folder}/LICENSE", "new license"), ($"{Folder}/Meerkat.dll", "no program"));
        var none = _directory.File("broken.tar.gz");
        File.WriteAllText(none, "this is no archive");

        Assert.Contains("holds no Meerkat", Assert.Throws<InvalidOperationException>(() => Installer().Install(withoutProgram)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Installer().Install(none));

        Assert.Equal("old program", File.ReadAllText(_program));
        Assert.Equal("old license", File.ReadAllText(_directory.File("LICENSE")));
        Assert.DoesNotContain(Directory.GetFiles(_directory.Path), file => file.EndsWith(".new", StringComparison.Ordinal));
    }

    [Fact]
    public void WhatAnInstallationThatWasCutShortLeft_IsRemoved()
    {
        File.WriteAllText(_program + ".new", "half a program");

        Installer().RemoveLeftovers();

        Assert.False(File.Exists(_program + ".new"));
        Assert.Equal("old program", File.ReadAllText(_program));
    }

    private string Archive(params (string Name, string Content)[] files) =>
        Archive(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, files);

    private string Archive(UnixFileMode mode, params (string Name, string Content)[] files)
    {
        var path = _directory.File(Guid.NewGuid().ToString("N")[..8] + ".tar.gz");
        using var file = File.Create(path);
        using var zipped = new GZipStream(file, CompressionLevel.Fastest);
        using var archive = new TarWriter(zipped, TarEntryFormat.Pax);
        archive.WriteEntry(new PaxTarEntry(TarEntryType.Directory, Folder + "/"));
        foreach (var (name, content) in files)
        {
            archive.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name)
            {
                Mode = mode,
                DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)),
            });
        }

        return path;
    }
}
