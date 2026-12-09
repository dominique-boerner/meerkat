using System.IO;
using Meerkat.App.Updates;
using Meerkat.Platform;

namespace Meerkat.Tests.App;

public sealed class UpdateComponentTests : IDisposable
{
    private const string ReleasesJson = """
        [
          { "tag_name": "v2.0.0", "draft": true, "prerelease": false, "body": "draft", "html_url": "https://github.com/dominique-boerner/meerkat/releases/tag/v2.0.0",
            "assets": [ { "name": "Meerkat-2.0.0-win-x64.zip", "size": 1, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v2.0.0/Meerkat-2.0.0-win-x64.zip" },
                        { "name": "SHA256SUMS.txt", "size": 1, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v2.0.0/SHA256SUMS.txt" } ] },
          { "tag_name": "v1.2.0-beta.1", "draft": false, "prerelease": true, "body": "beta", "html_url": "https://github.com/dominique-boerner/meerkat/releases/tag/v1.2.0-beta.1",
            "assets": [ { "name": "Meerkat-1.2.0-beta.1-win-x64.zip", "size": 300, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.2.0-beta.1/Meerkat-1.2.0-beta.1-win-x64.zip" },
                        { "name": "SHA256SUMS.txt", "size": 1, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.2.0-beta.1/SHA256SUMS.txt" } ] },
          { "tag_name": "v1.0.0", "draft": false, "prerelease": false, "body": "first", "html_url": "https://github.com/dominique-boerner/meerkat/releases/tag/v1.0.0",
            "assets": [ { "name": "Meerkat-1.0.0-win-x64.zip", "size": 100, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.0.0/Meerkat-1.0.0-win-x64.zip" },
                        { "name": "SHA256SUMS.txt", "size": 1, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.0.0/SHA256SUMS.txt" } ] },
          { "tag_name": "v1.1.0", "draft": false, "prerelease": false, "body": "second", "html_url": "https://github.com/dominique-boerner/meerkat/releases/tag/v1.1.0",
            "assets": [ { "name": "Meerkat-1.1.0-win-x64.zip", "size": 200, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/Meerkat-1.1.0-win-x64.zip" },
                        { "name": "Meerkat-1.1.0-win-x64-self-contained.zip", "size": 9000, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/Meerkat-1.1.0-win-x64-self-contained.zip" },
                        { "name": "SHA256SUMS.txt", "size": 1, "browser_download_url": "https://github.com/dominique-boerner/meerkat/releases/download/v1.1.0/SHA256SUMS.txt" } ] },
          { "tag_name": "v1.5.0", "draft": false, "prerelease": false, "body": "foreign host", "html_url": "https://github.com/dominique-boerner/meerkat/releases/tag/v1.5.0",
            "assets": [ { "name": "Meerkat-1.5.0-win-x64.zip", "size": 1, "browser_download_url": "https://example.com/Meerkat-1.5.0-win-x64.zip" },
                        { "name": "SHA256SUMS.txt", "size": 1, "browser_download_url": "https://example.com/SHA256SUMS.txt" } ] },
          { "tag_name": "nightly", "draft": false, "prerelease": false, "body": "", "html_url": "", "assets": [] }
        ]
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Meerkat.Tests", Guid.NewGuid().ToString("N"));

    public UpdateComponentTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.0.0-beta.1", "1.0.0")]
    [InlineData("1.0.0-alpha", "1.0.0-beta")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.10")]
    [InlineData("1.0.0-beta", "1.0.0-beta.1")]
    [InlineData("1.0.0-1", "1.0.0-alpha")]
    public void SemanticVersion_OrdersByPrecedence(string lower, string higher)
    {
        Assert.True(FakeReleaseFeed.Parse(lower) < FakeReleaseFeed.Parse(higher));
        Assert.True(FakeReleaseFeed.Parse(higher) > FakeReleaseFeed.Parse(lower));
    }

    [Fact]
    public void SemanticVersion_IgnoresTagPrefixAndBuildMetadata()
    {
        Assert.True(SemanticVersion.TryParse("v1.2.3-rc.1+abc123", out var version));

        Assert.Equal(new SemanticVersion(1, 2, 3, "rc.1"), version);
        Assert.Equal("1.2.3-rc.1", version.ToString());
        Assert.Equal(FakeReleaseFeed.Parse("1.2.3"), FakeReleaseFeed.Parse("1.2.3+build"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    [InlineData("nightly")]
    public void SemanticVersion_RejectsMalformedText(string? text)
    {
        Assert.False(SemanticVersion.TryParse(text, out _));
    }

    [Fact]
    public void Parser_SelectsHighestStableReleaseFromTrustedDownloads()
    {
        var release = GitHubReleaseParser.SelectLatest(ReleasesJson, includePrerelease: false, selfContained: false);

        Assert.NotNull(release);
        Assert.Equal("1.1.0", release.Version.ToString());
        Assert.Equal("second", release.Notes);
        Assert.Equal("Meerkat-1.1.0-win-x64.zip", release.AssetName);
        Assert.Equal(200, release.AssetSize);
        Assert.EndsWith("/v1.1.0/SHA256SUMS.txt", release.ChecksumsUrl);
    }

    [Fact]
    public void Parser_OffersPrereleasesOnlyOnThePrereleaseChannel()
    {
        var release = GitHubReleaseParser.SelectLatest(ReleasesJson, includePrerelease: true, selfContained: false);

        Assert.Equal("1.2.0-beta.1", release?.Version.ToString());
    }

    [Fact]
    public void Parser_PicksTheArchiveMatchingTheInstalledFlavor()
    {
        var release = GitHubReleaseParser.SelectLatest(ReleasesJson, includePrerelease: false, selfContained: true);

        Assert.Equal("Meerkat-1.1.0-win-x64-self-contained.zip", release?.AssetName);
        Assert.Equal(9000, release?.AssetSize);
    }

    [Fact]
    public void ChecksumFile_FindsAndComputesHashes()
    {
        const string content = "aaa111  Meerkat-1.1.0-win-x64.zip\nbbb222  Meerkat-1.1.0-win-x64-self-contained.zip\n";
        var file = Path.Combine(_directory, "data.bin");
        File.WriteAllText(file, "abc");

        Assert.Equal("bbb222", ChecksumFile.FindHash(content, "Meerkat-1.1.0-win-x64-self-contained.zip"));
        Assert.Null(ChecksumFile.FindHash(content, "missing.zip"));
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ChecksumFile.ComputeHash(file));
    }


    [Fact]
    public void ReleaseNotes_AreHeadingsAndPoints_ThatWrapWhereTheWindowEnds()
    {
        const string markdown =
            "### Changed\n\n" +
            "- The settings have a *new look*, and\n  less on each page.\n" +
            "  - `General` is down to what most\n    people set.\n" +
            "- See [the docs](https://example.org).\n\n" +
            "A closing word.\n\n" +
            "**Full Changelog**: https://github.com/x/y/compare/v1...v2\n";

        var lines = ReleaseNotesFormatter.ToLines(markdown);

        // A point the file breaks over two lines is one point, and one below another knows its depth.
        Assert.Equal(
            [
                new ReleaseNoteLine("Changed", IsHeading: true, IsBullet: false, 0),
                new ReleaseNoteLine("The settings have a new look, and less on each page.", IsHeading: false, IsBullet: true, 0),
                new ReleaseNoteLine("General is down to what most people set.", IsHeading: false, IsBullet: true, 1),
                new ReleaseNoteLine("See the docs.", IsHeading: false, IsBullet: true, 0),
                new ReleaseNoteLine("A closing word.", IsHeading: false, IsBullet: false, 0),
            ],
            lines);
        Assert.Equal(16, lines[2].Indent.Left);
        Assert.Empty(ReleaseNotesFormatter.ToLines(string.Empty));
    }

    [Fact]
    public void Changelog_SaysWhatAVersionBrought()
    {
        const string changelog =
            "# Changelog\n\n## [Unreleased]\n\n- Not out yet.\n\n" +
            "## [2.7.0] - 2026-12-08\n\n### Added\n\n- Reports.\r\n\n" +
            "## [2.6.0] - 2026-12-08\n\n- Older.\n";

        Assert.Equal("### Added\n\n- Reports.", Changelog.Section(changelog, "2.7.0"));
        Assert.Equal("- Older.", Changelog.Section(changelog, "2.6.0"));
        Assert.Equal(string.Empty, Changelog.Section(changelog, "9.9.9"));

        // The changelog Meerkat is built with is the one of the repository.
        Assert.StartsWith("### Added", Changelog.Of("1.0.0"), StringComparison.Ordinal);
    }
    [Fact]
    public void ReleaseNotes_AreReadableWithoutMarkdownRendering()
    {
        const string markdown = "## What's Changed\n* Add **update** check by @someone\n- Fix `tray` icon\n\n\n**Full Changelog**: https://github.com/x/y/compare/v1...v2\n";

        Assert.Equal(
            $"What's Changed{Environment.NewLine}•  Add update check by @someone{Environment.NewLine}•  Fix tray icon",
            ReleaseNotesFormatter.ToPlainText(markdown));
        Assert.Equal(["Add update check by @someone"], ReleaseNotesFormatter.GetHighlights(markdown, maximum: 1));
        Assert.Empty(ReleaseNotesFormatter.GetHighlights("**Full Changelog**: https://example.com", maximum: 3));
    }
}
