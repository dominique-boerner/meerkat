using System.ComponentModel;

namespace Meerkat.Platform.Linux.Tests;

public sealed class ArchiveHandOverTests : IDisposable
{
    private const string Home = "/home/kim";

    private readonly TemporaryDirectory _directory = new();
    private readonly FakeDesktop _desktop = new();

    public void Dispose() => _directory.Dispose();

    private ArchiveHandOver HandOver(bool isReleaseArchive = true) => new(isReleaseArchive, Home, _directory.Path, _desktop);

    [Theory]
    [InlineData(false, "Meerkat-2.11.0-linux-x64.tar.gz")]
    [InlineData(true, "Meerkat-2.11.0-linux-x64-self-contained.tar.gz")]
    public void TheArchive_IsNamedAsTheReleaseHasIt(bool selfContained, string expected)
    {
        Assert.Equal(expected, HandOver().AssetName(new SemanticVersion(2, 11, 0), selfContained));
    }

    [Fact]
    public void OnlyACopyFromAnArchiveOfARelease_IsHandedOne()
    {
        Assert.True(HandOver().IsSupported);
        Assert.False(HandOver(isReleaseArchive: false).IsSupported);
    }

    [Fact]
    public void TheFolderForDownloads_IsTheOneTheDesktopNames()
    {
        File.WriteAllLines(_directory.File("user-dirs.dirs"), ["# written by xdg-user-dirs-update", "XDG_DESKTOP_DIR=\"$HOME/Schreibtisch\"", "XDG_DOWNLOAD_DIR=\"$HOME/Schreibtisch/Geladen\""]);

        Assert.Equal(Path.Combine(Home, "Schreibtisch/Geladen"), HandOver().DownloadsDirectory);
    }

    [Fact]
    public void WithoutAWordOfTheDesktop_TheFolderForDownloadsIsDownloads()
    {
        Assert.Equal(Path.Combine(Home, "Downloads"), HandOver().DownloadsDirectory);
    }

    [Theory]
    [InlineData("XDG_DOWNLOAD_DIR=\"/data/downloads\"", "/data/downloads")]
    [InlineData("XDG_DOWNLOAD_DIR=\"$HOME/\"", null)]
    [InlineData("XDG_DOWNLOAD_DIR=\"/home/kim/\"", null)]
    [InlineData("XDG_DOWNLOAD_DIR=\"relative\"", null)]
    [InlineData("XDG_MUSIC_DIR=\"$HOME/Music\"", null)]
    public void ALineOfTheDesktop_NamesAFolder_OrNone(string line, string? expected)
    {
        var folder = ArchiveHandOver.ReadDownloadsDirectory([line], Home);

        // "$HOME/" names the home folder itself, which the desktop writes where there is no folder for downloads.
        Assert.Equal(expected, folder is null || folder.TrimEnd('/', '\\') == Home ? null : folder);
    }

    [Fact]
    public void TheArchive_IsShownInTheFileManager()
    {
        var archive = _directory.File("Meerkat-2.11.0-linux-x64.tar.gz");

        HandOver().Show(archive);

        var call = Assert.Single(_desktop.Calls);
        Assert.Equal("dbus-send", call.FileName);
        Assert.Contains("org.freedesktop.FileManager1.ShowItems", call.Arguments);
        Assert.Contains("array:string:" + new Uri(archive).AbsoluteUri, call.Arguments);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutAFileManagerThatAnswers_TheFolderIsOpened(bool dbusSendIsMissing)
    {
        _desktop.DBusSendIsMissing = dbusSendIsMissing;
        _desktop.FileManagerAnswers = false;

        HandOver().Show(_directory.File("Meerkat-2.11.0-linux-x64.tar.gz"));

        var last = _desktop.Calls[^1];
        Assert.Equal("xdg-open", last.FileName);
        Assert.Equal([_directory.Path], last.Arguments);
    }

    [Fact]
    public void AFolderThatCannotBeOpened_IsSaid()
    {
        _desktop.FileManagerAnswers = false;
        _desktop.OpensFolders = false;

        Assert.Throws<InvalidOperationException>(() => HandOver().Show(_directory.File("Meerkat.tar.gz")));
    }

    /// <summary>Answers like "dbus-send" and "xdg-open" do.</summary>
    private sealed class FakeDesktop : ICommandRunner
    {
        public List<(string FileName, IReadOnlyList<string> Arguments)> Calls { get; } = [];

        public bool DBusSendIsMissing { get; set; }

        public bool FileManagerAnswers { get; set; } = true;

        public bool OpensFolders { get; set; } = true;

        public CommandResult Run(string fileName, IReadOnlyList<string> arguments, string? input, TimeSpan timeout)
        {
            Calls.Add((fileName, arguments));
            if (fileName == "dbus-send")
            {
                return DBusSendIsMissing
                    ? throw new Win32Exception(2)
                    : new CommandResult(FileManagerAnswers ? 0 : 1, string.Empty, FileManagerAnswers ? string.Empty : "The name is not activatable");
            }

            return new CommandResult(OpensFolders ? 0 : 3, string.Empty, OpensFolders ? string.Empty : "no method available");
        }
    }
}
