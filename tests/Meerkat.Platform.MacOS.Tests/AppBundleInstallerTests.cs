using System.Diagnostics;

namespace Meerkat.Platform.MacOS.Tests;

public sealed class AppBundleInstallerTests : IDisposable
{
    private const string Team = "ABCDE12345";

    private readonly TemporaryDirectory _directory = new();
    private readonly FakeTools _tools = new();
    private readonly string _bundle;
    private readonly string _image;

    public AppBundleInstallerTests()
    {
        var applications = Path.Combine(_directory.Path, "Applications");
        _bundle = Path.Combine(applications, "Meerkat.app");
        WriteBundle(_bundle, "old");
        _image = Path.Combine(_directory.Path, "Meerkat-2.11.0-osx-arm64.dmg");
        File.WriteAllText(_image, "a disk image");
        _tools.Teams[_bundle] = Team;
    }

    public void Dispose() => _directory.Dispose();

    private string Aside => Path.Combine(Path.GetDirectoryName(_bundle)!, ".Meerkat.app.old");

    private string Incoming => Path.Combine(Path.GetDirectoryName(_bundle)!, ".Meerkat.app.new");

    private AppBundleInstaller Installer(string? bundle = "", bool writable = true) =>
        new(bundle == string.Empty ? _bundle : bundle, _tools, _ => writable, Path.Combine(_directory.Path, "tmp"));

    [Fact]
    public void OnlyAnAppOfARelease_InAFolderTheUserMayWriteTo_ReplacesItself()
    {
        Assert.True(Installer().IsSupported);
        Assert.True(Installer().InstallsRelease);

        // Outside an app, as a build that was started with "dotnet run".
        Assert.False(Installer(bundle: null).IsSupported);

        // In a folder of an administrator: the download is handed over instead.
        Assert.False(Installer(writable: false).IsSupported);

        // Signed ad hoc, as a build from the source: there is no team to compare the new app with.
        _tools.Teams[_bundle] = "not set";
        Assert.False(Installer().IsSupported);
        Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));
    }

    [Fact]
    public void TheAppOfTheDiskImage_TakesThePlaceOfTheOneThatRuns()
    {
        var installer = Installer();

        installer.Install(_image);

        Assert.Equal("new", ReadBundle(_bundle));
        Assert.Equal("old", ReadBundle(Aside));
        Assert.False(Directory.Exists(Incoming));
        Assert.Equal(
            ["hdiutil attach", "codesign --verify", "codesign --display", "ditto", "hdiutil detach"],
            _tools.Calls.Where(call => !call.EndsWith(_bundle, StringComparison.Ordinal)).Select(call => call.StartsWith("/usr/bin/ditto ", StringComparison.Ordinal)
                ? "ditto"
                : string.Join(' ', call.Split(' ').Take(2)).Replace("/usr/bin/", string.Empty, StringComparison.Ordinal)));
        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory.Path, "tmp")));

        // The old app is removed at the next start, when nothing runs from it any more.
        installer.RemoveLeftovers();
        Assert.False(Directory.Exists(Aside));
        Assert.Equal("new", ReadBundle(_bundle));
    }

    [Theory]
    [InlineData("ZZZZZ99999")]
    [InlineData("not set")]
    public void AnAppOfAnotherTeam_OrOfNone_IsNotInstalled(string team)
    {
        _tools.TeamOfTheImage = team;

        var failure = Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        Assert.Contains("It was not installed", failure.Message, StringComparison.Ordinal);
        AssertUntouched();
    }

    [Fact]
    public void AnAppWhoseSignatureIsNotValid_IsNotInstalled()
    {
        _tools.SignatureIsValid = false;

        var failure = Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        Assert.Contains("a sealed resource is missing or invalid", failure.Message, StringComparison.Ordinal);
        AssertUntouched();
    }

    [Fact]
    public void ADiskImageWithoutTheApp_OrOneThatCannotBeOpened_IsNotInstalled()
    {
        _tools.ImageHoldsTheApp = false;
        Assert.Contains("holds no Meerkat.app", Assert.Throws<InvalidOperationException>(() => Installer().Install(_image)).Message, StringComparison.Ordinal);
        AssertUntouched();

        _tools.ImageOpens = false;
        Assert.Contains("could not be opened", Assert.Throws<InvalidOperationException>(() => Installer().Install(_image)).Message, StringComparison.Ordinal);
        AssertUntouched();
    }

    [Fact]
    public void ADiskImageThatCannotBeOpened_LeavesNoFolderToMountItIn()
    {
        _tools.ImageOpens = false;

        Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory.Path, "tmp")));
    }

    [Fact]
    public void ACopyThatFails_LeavesTheAppThatRunsInPlace()
    {
        _tools.CopyFails = true;

        Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        AssertUntouched();
    }

    [Fact]
    public void WhatAnEarlierInstallationLeft_IsRemovedBeforeTheNext()
    {
        WriteBundle(Aside, "older");
        WriteBundle(Incoming, "half a copy");

        Installer().Install(_image);

        Assert.Equal("new", ReadBundle(_bundle));
        Assert.Equal("old", ReadBundle(Aside));
    }

    [Fact]
    public void TheTeam_IsReadFromWhatCodesignSays()
    {
        _tools.Teams["/x/Signed.app"] = Team;
        _tools.Teams["/x/AdHoc.app"] = "not set";

        Assert.Equal(Team, AppBundleInstaller.TeamOf(_tools, "/x/Signed.app"));
        Assert.Null(AppBundleInstaller.TeamOf(_tools, "/x/AdHoc.app"));
        Assert.Null(AppBundleInstaller.TeamOf(_tools, "/x/Unsigned.app"));
    }

    // The real hdiutil, codesign and ditto, with an app and a disk image made for the purpose. The
    // app is signed ad hoc, which has no team, so the team is given.
    [OnMacOSFact]
    public void OnAMac_TheAppOfARealDiskImageIsVerifiedAndPutInPlace()
    {
        var tools = new SystemToolRunner();
        var installed = Path.Combine(_directory.Path, "Real", "Meerkat.app");
        var source = Path.Combine(_directory.Path, "Source");
        var next = Path.Combine(source, "Meerkat.app");
        WriteRealBundle(installed, "old");
        WriteRealBundle(next, "new");
        Run(tools, "/usr/bin/codesign", "--force", "--sign", "-", installed);
        Run(tools, "/usr/bin/codesign", "--force", "--sign", "-", next);
        var image = Path.Combine(_directory.Path, "Real.dmg");

        // HFS+, as build/Publish-MacOS.sh makes the image of a release. With APFS, which hdiutil takes by itself,
        // it at times leaves the image it just made attached, and opening it right after that fails with
        // "Resource temporarily unavailable".
        Run(tools, "/usr/bin/hdiutil", "create", "-srcfolder", source, "-volname", "Meerkat", "-fs", "HFS+", "-format", "UDZO", image);

        Assert.Null(AppBundleInstaller.TeamOf(tools, installed));
        var installer = new AppBundleInstaller(installed, tools, temporaryDirectory: Path.Combine(_directory.Path, "tmp"), teamOf: _ => Team);
        Assert.True(installer.IsSupported);

        installer.Install(image);

        Assert.Equal("new", File.ReadAllText(Path.Combine(installed, "Contents", "Resources", "version.txt")));
        Assert.Equal(0, tools.Run("/usr/bin/codesign", ["--verify", "--deep", "--strict", installed], TimeSpan.FromMinutes(1)).ExitCode);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory.Path, "tmp")));
        installer.RemoveLeftovers();
        Assert.Equal(["Meerkat.app"], Directory.GetFileSystemEntries(Path.GetDirectoryName(installed)!).Select(Path.GetFileName));
    }

    private static void Run(SystemToolRunner tools, string fileName, params string[] arguments)
    {
        var result = tools.Run(fileName, arguments, TimeSpan.FromMinutes(2));
        Assert.True(result.ExitCode == 0, $"{fileName} {string.Join(' ', arguments)}: {result.Error}{result.Output}");
    }

    private static void WriteRealBundle(string bundle, string version)
    {
        Directory.CreateDirectory(Path.Combine(bundle, "Contents", "MacOS"));
        Directory.CreateDirectory(Path.Combine(bundle, "Contents", "Resources"));
        File.WriteAllText(Path.Combine(bundle, "Contents", "Resources", "version.txt"), version);
        File.WriteAllText(
            Path.Combine(bundle, "Contents", "Info.plist"),
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
              <key>CFBundleExecutable</key><string>Meerkat</string>
              <key>CFBundleIdentifier</key><string>io.github.dominique-boerner.meerkat.test</string>
              <key>CFBundlePackageType</key><string>APPL</string>
            </dict></plist>
            """);
        var program = Path.Combine(bundle, "Contents", "MacOS", "Meerkat");
        File.WriteAllText(program, "#!/bin/sh\nexit 0\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    private void AssertUntouched()
    {
        Assert.Equal("old", ReadBundle(_bundle));
        Assert.False(Directory.Exists(Aside));
        Assert.False(Directory.Exists(Incoming));
    }

    private static void WriteBundle(string bundle, string version)
    {
        Directory.CreateDirectory(Path.Combine(bundle, "Contents", "MacOS"));
        File.WriteAllText(Path.Combine(bundle, "Contents", "MacOS", "Meerkat"), version);
    }

    private static string ReadBundle(string bundle) => File.ReadAllText(Path.Combine(bundle, "Contents", "MacOS", "Meerkat"));

    /// <summary>Answers like hdiutil, codesign and ditto do, with folders in place of a disk image.</summary>
    private sealed class FakeTools : IToolRunner
    {
        public Dictionary<string, string> Teams { get; } = [];

        public List<string> Calls { get; } = [];

        public string TeamOfTheImage { get; set; } = Team;

        public bool SignatureIsValid { get; set; } = true;

        public bool ImageHoldsTheApp { get; set; } = true;

        public bool ImageOpens { get; set; } = true;

        public bool CopyFails { get; set; }

        private HashSet<string> Mounted { get; } = [];

        public ToolResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
        {
            Calls.Add($"{fileName} {string.Join(' ', arguments)}");
            var tool = Path.GetFileName(fileName);
            if (tool == "hdiutil" && arguments[0] == "attach")
            {
                if (!ImageOpens)
                {
                    return new ToolResult(1, string.Empty, "hdiutil: attach failed - image not recognized");
                }

                var mount = arguments[^2];
                Mounted.Add(mount);
                if (ImageHoldsTheApp)
                {
                    WriteBundle(Path.Combine(mount, "Meerkat.app"), "new");
                    Teams[Path.Combine(mount, "Meerkat.app")] = TeamOfTheImage;
                }

                return new ToolResult(0, string.Empty, string.Empty);
            }

            if (tool == "hdiutil" && arguments[0] == "detach")
            {
                // As the real one answers for a folder nothing is mounted in.
                if (!Mounted.Remove(arguments[^1]))
                {
                    return new ToolResult(1, string.Empty, "hdiutil: detach failed - No such file or directory");
                }

                foreach (var entry in Directory.GetDirectories(arguments[^1]))
                {
                    Directory.Delete(entry, recursive: true);
                }

                return new ToolResult(0, string.Empty, string.Empty);
            }

            if (tool == "codesign" && arguments[0] == "--verify")
            {
                return SignatureIsValid ? new ToolResult(0, string.Empty, string.Empty) : new ToolResult(1, string.Empty, "Meerkat.app: a sealed resource is missing or invalid");
            }

            if (tool == "codesign" && arguments[0] == "--display")
            {
                return Teams.TryGetValue(arguments[^1], out var team)
                    ? new ToolResult(0, string.Empty, $"Executable={arguments[^1]}\nIdentifier=meerkat\nTeamIdentifier={team}\n")
                    : new ToolResult(1, string.Empty, $"{arguments[^1]}: code object is not signed at all");
            }

            if (tool == "ditto")
            {
                if (CopyFails)
                {
                    // Half a copy is left, as when the disk is full.
                    Directory.CreateDirectory(arguments[1]);
                    return new ToolResult(1, string.Empty, "ditto: No space left on device");
                }

                foreach (var file in Directory.GetFiles(arguments[0], "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(arguments[1], Path.GetRelativePath(arguments[0], file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }

                return new ToolResult(0, string.Empty, string.Empty);
            }

            throw new UnreachableException(fileName);
        }
    }
}
