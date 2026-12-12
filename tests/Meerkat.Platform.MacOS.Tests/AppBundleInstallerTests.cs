using System.ComponentModel;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAppOfTheDiskImage_TakesThePlaceOfTheOneThatRuns(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        var installer = Installer();

        installer.Install(_image);

        Assert.Equal("new", ReadBundle(_bundle));
        Assert.Equal("old", ReadBundle(Aside));
        Assert.False(Directory.Exists(Incoming));
        var (attach, eject) = diskutilMountsImages
            ? ("diskutil image attach --readOnly --nobrowse --mountPoint", "diskutil eject")
            : ("hdiutil attach -nobrowse -readonly -noautoopen -mountpoint", "hdiutil detach");
        Assert.Equal(
            ["codesign --display --verbose=2", "diskutil image attach --help", attach, "codesign --verify --deep --strict", "codesign --display --verbose=2", "ditto", eject],
            _tools.Calls);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory.Path, "tmp")));

        // The old app is removed at the next start, when nothing runs from it any more.
        installer.RemoveLeftovers();
        Assert.False(Directory.Exists(Aside));
        Assert.Equal("new", ReadBundle(_bundle));
    }

    [Theory]
    [InlineData("ZZZZZ99999", true)]
    [InlineData("ZZZZZ99999", false)]
    [InlineData("not set", true)]
    [InlineData("not set", false)]
    public void AnAppOfAnotherTeam_OrOfNone_IsNotInstalled(string team, bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        _tools.TeamOfTheImage = team;

        var failure = Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        Assert.Contains("It was not installed", failure.Message, StringComparison.Ordinal);
        AssertUntouched();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAppWhoseSignatureIsNotValid_IsNotInstalled(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        _tools.SignatureIsValid = false;

        var failure = Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        Assert.Contains("a sealed resource is missing or invalid", failure.Message, StringComparison.Ordinal);
        AssertUntouched();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADiskImageWithoutTheApp_OrOneThatCannotBeOpened_IsNotInstalled(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        _tools.ImageHoldsTheApp = false;
        Assert.Contains("holds no Meerkat.app", Assert.Throws<InvalidOperationException>(() => Installer().Install(_image)).Message, StringComparison.Ordinal);
        AssertUntouched();

        _tools.ImageOpens = false;
        var failure = Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));
        Assert.Contains("could not be opened", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("deprecated", failure.Message, StringComparison.Ordinal);
        AssertUntouched();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADiskImageThatCannotBeOpened_LeavesNoFolderToMountItIn(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        _tools.ImageOpens = false;

        Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory.Path, "tmp")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACopyThatFails_LeavesTheAppThatRunsInPlace(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        _tools.CopyFails = true;

        Assert.Throws<InvalidOperationException>(() => Installer().Install(_image));

        AssertUntouched();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatAnEarlierInstallationLeft_IsRemovedBeforeTheNext(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        WriteBundle(Aside, "older");
        WriteBundle(Incoming, "half a copy");

        Installer().Install(_image);

        Assert.Equal("new", ReadBundle(_bundle));
        Assert.Equal("old", ReadBundle(Aside));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADiskImageThatIsStillInUse_IsEjectedByForce(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        _tools.VolumeIsInUse = true;

        Installer().Install(_image);

        Assert.Equal("new", ReadBundle(_bundle));
        string[] ejects = diskutilMountsImages ? ["diskutil eject", "diskutil eject force"] : ["hdiutil detach", "hdiutil detach -force"];
        Assert.Equal(ejects, _tools.Calls.TakeLast(2));
        Assert.Empty(Directory.GetDirectories(Path.Combine(_directory.Path, "tmp")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhichToolMountsDiskImages_IsAskedOnce_AndOnlyToInstall(bool diskutilMountsImages)
    {
        _tools.DiskutilMountsImages = diskutilMountsImages;
        var installer = Installer();

        Assert.True(installer.IsSupported);
        installer.RemoveLeftovers();
        Assert.DoesNotContain(_tools.Calls, call => call.Contains("diskutil", StringComparison.Ordinal));

        installer.Install(_image);
        installer.Install(_image);

        Assert.Single(_tools.Calls, call => call == "diskutil image attach --help");
    }

    [Fact]
    public void ADiskutilThatCannotBeStarted_LeavesTheDiskImageToHdiutil()
    {
        _tools.DiskutilIsMissing = true;

        Installer().Install(_image);

        Assert.Equal("new", ReadBundle(_bundle));
        Assert.Contains("hdiutil attach -nobrowse -readonly -noautoopen -mountpoint", _tools.Calls);
        Assert.Contains("hdiutil detach", _tools.Calls);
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

    // The real hdiutil, diskutil, codesign and ditto, with an app and a disk image made for the
    // purpose. The app is signed ad hoc, which has no team, so the team is given.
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

    /// <summary>Answers like diskutil, hdiutil, codesign and ditto do, with folders in place of a disk image.</summary>
    private sealed class FakeTools : IToolRunner
    {
        private const string AttachIsDeprecated = "hdiutil: WARNING: 'hdiutil attach -nobrowse -readonly -mountpoint ...' is deprecated. Please use 'diskutil image attach --mountOptions nobrowse --readOnly --mountPoint ...' instead.\n";
        private const string DetachIsDeprecated = "hdiutil: WARNING: 'hdiutil detach ...' is deprecated. Please use 'diskutil eject ...' instead.\n";

        public Dictionary<string, string> Teams { get; } = [];

        public List<string> Calls { get; } = [];

        public bool DiskutilMountsImages { get; set; }

        public bool DiskutilIsMissing { get; set; }

        public string TeamOfTheImage { get; set; } = Team;

        public bool SignatureIsValid { get; set; } = true;

        public bool ImageHoldsTheApp { get; set; } = true;

        public bool ImageOpens { get; set; } = true;

        public bool VolumeIsInUse { get; set; }

        public bool CopyFails { get; set; }

        private HashSet<string> Mounted { get; } = [];

        public ToolResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
        {
            var tool = Path.GetFileName(fileName);

            // Without the paths, which differ from one run to the next.
            Calls.Add(string.Join(' ', arguments.Where(argument => !Path.IsPathRooted(argument)).Prepend(tool)));
            if (tool == "diskutil" && DiskutilIsMissing)
            {
                throw new Win32Exception(2);
            }

            if (tool == "diskutil" && arguments[0] == "image")
            {
                if (!DiskutilMountsImages)
                {
                    return new ToolResult(1, string.Empty, "diskutil: did not recognize verb \"image\"; type \"diskutil\" for a list");
                }

                return arguments[^1] == "--help"
                    ? new ToolResult(0, "OVERVIEW: Attach a disk image as a device.", string.Empty)
                    : Attach(arguments, "--mountPoint", string.Empty, "Error: The disk image is corrupted");
            }

            if (tool == "diskutil" && arguments[0] == "eject")
            {
                return Eject(arguments, "force", string.Empty, $"Failed to find disk {arguments[^1]}", "Unmount of disk13 failed: at least one volume could not be unmounted");
            }

            if (tool == "hdiutil" && arguments[0] == "attach")
            {
                return Attach(arguments, "-mountpoint", DiskutilMountsImages ? AttachIsDeprecated : string.Empty, "hdiutil: attach failed - image not recognized");
            }

            if (tool == "hdiutil" && arguments[0] == "detach")
            {
                return Eject(arguments, "-force", DiskutilMountsImages ? DetachIsDeprecated : string.Empty, "hdiutil: detach failed - No such file or directory", "hdiutil: couldn't unmount \"disk13\" - Resource busy");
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

        private ToolResult Attach(IReadOnlyList<string> arguments, string mountOption, string warning, string failure)
        {
            if (!ImageOpens)
            {
                return new ToolResult(1, string.Empty, warning + failure);
            }

            var mount = arguments.SkipWhile(argument => argument != mountOption).ElementAt(1);
            Mounted.Add(mount);
            if (ImageHoldsTheApp)
            {
                WriteBundle(Path.Combine(mount, "Meerkat.app"), "new");
                Teams[Path.Combine(mount, "Meerkat.app")] = TeamOfTheImage;
            }

            return new ToolResult(0, string.Empty, warning);
        }

        private ToolResult Eject(IReadOnlyList<string> arguments, string forceOption, string warning, string notMounted, string refusal)
        {
            // As the real ones answer for a folder nothing is mounted in.
            if (!Mounted.Contains(arguments[^1]))
            {
                return new ToolResult(1, string.Empty, warning + notMounted);
            }

            if (VolumeIsInUse && !arguments.Contains(forceOption))
            {
                return new ToolResult(1, string.Empty, warning + refusal);
            }

            Mounted.Remove(arguments[^1]);
            foreach (var entry in Directory.GetDirectories(arguments[^1]))
            {
                Directory.Delete(entry, recursive: true);
            }

            return new ToolResult(0, string.Empty, warning);
        }
    }
}
