using System.IO;
using Meerkat.Docs;

namespace Meerkat.Tests.Docs;

public sealed class DocsSiteTests : IDisposable
{
    private static readonly string Root = FindRoot();

    private readonly TemporaryDirectory _repository = new();

    public void Dispose() => _repository.Dispose();

    [Fact]
    public void DocumentationOfThisRepository_IsInOrder()
    {
        var content = DocsSite.Read(Path.Combine(Root, "docs"));

        Assert.Empty(content.Problems);
        Assert.NotEmpty(content.Pages);
    }

    [Fact]
    public void Pages_ComeInTheOrderTheFirstPageListsThem_UnderItsHeadings()
    {
        Write("README.md", "# Documentation\n\n## Use\n\n- [Updates](use/updates.md): how\n\n## Install\n\n- [On Windows](install/windows.md)\n");
        Write("install/windows.md", "# Install on Windows\n\nText.\n");
        Write("use/updates.md", "# Updates\n\nText.\n");

        var content = Read();

        Assert.Empty(content.Problems);
        Assert.Equal(["README.md", "use/updates.md", "install/windows.md"], content.Pages.Select(page => page.Source));
        Assert.Equal(["", "Use", "Install"], content.Pages.Select(page => page.Section));
        Assert.Equal(["Documentation", "Updates", "On Windows"], content.Pages.Select(page => page.Label));
        Assert.Equal(["", "use/updates/", "install/windows/"], content.Pages.Select(page => page.Url));
    }

    [Fact]
    public void APage_GivesItsTitleAndTheParagraphBelowIt_ApartFromItsText()
    {
        Write("README.md", "# Documentation\n\nAll of *it*.\n\n## Use\n\nMore.\n");

        var page = Assert.Single(Read().Pages);

        Assert.Equal("Documentation", page.Title);
        Assert.Equal("<p>All of <em>it</em>.</p>\n", page.Lead);
        Assert.DoesNotContain("<h1", page.Body, StringComparison.Ordinal);
        Assert.Contains("<h2 id=\"use\">Use</h2>", page.Body, StringComparison.Ordinal);
        Assert.Equal([new DocsHeading(2, "use", "Use")], page.Headings);
    }

    [Fact]
    public void ALinkToAPage_LeadsToItsFolderOnTheWebsite_FromWhereThePageIs()
    {
        Write("README.md", "# Documentation\n\n- [Updates](use/updates.md)\n- [Windows](install/windows.md)\n");
        Write("install/windows.md", "# Windows\n\nSee [updates](../use/updates.md#the-check) and [all](../README.md).\n");
        Write("use/updates.md", "# Updates\n\n## The check\n\nSee [above](#the-check).\n");

        var content = Read();

        Assert.Empty(content.Problems);
        var windows = content.Pages.Single(page => page.Source == "install/windows.md");
        Assert.Contains("href=\"../../use/updates/#the-check\"", windows.Lead, StringComparison.Ordinal);
        Assert.Contains("href=\"../../\"", windows.Lead, StringComparison.Ordinal);
        Assert.Contains("href=\"use/updates/\"", content.Pages[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkToAFileOfTheRepository_LeadsToGitHub()
    {
        File.WriteAllText(_repository.File("LICENSE"), "MIT");
        Directory.CreateDirectory(_repository.File("samples"));
        Write("README.md", "# Documentation\n\nThe [license](../LICENSE) and the [samples](../samples).\n");

        var content = Read();

        Assert.Empty(content.Problems);
        Assert.Contains("href=\"https://github.com/dominique-boerner/meerkat/blob/main/LICENSE\"", content.Pages[0].Lead, StringComparison.Ordinal);
        Assert.Contains("href=\"https://github.com/dominique-boerner/meerkat/tree/main/samples\"", content.Pages[0].Lead, StringComparison.Ordinal);
    }

    [Fact]
    public void APicture_IsTakenAlong()
    {
        Write("README.md", "# Documentation\n\n- [Panel](use/panel.md)\n");
        Write("use/panel.md", "# Panel\n\nText.\n\n![The panel](../images/panel.png)\n");
        Write("images/panel.png", "png");
        var target = _repository.File("site");

        var content = Read();
        DocsSite.Publish(_repository.File("docs"), content, target);

        Assert.Empty(content.Problems);
        Assert.Equal(["images/panel.png"], content.Assets);
        Assert.Contains("src=\"../../images/panel.png\"", content.Pages[1].Body, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(target, "images", "panel.png")));
    }

    [Theory]
    [InlineData("[gone](use/gone.md)", "README.md: the link use/gone.md leads to a file that is not there.")]
    [InlineData("[gone](../GONE.md)", "README.md: the link ../GONE.md leads to a file that is not there.")]
    [InlineData("[part](use/updates.md#gone)", "README.md: the link use/updates.md#gone names a heading that use/updates.md does not have.")]
    [InlineData("[part](#gone)", "README.md: the link #gone names a heading this page does not have.")]
    public void ALinkThatLeadsNowhere_IsAProblem(string link, string problem)
    {
        Write("README.md", $"# Documentation\n\n- [Updates](use/updates.md)\n\nSee {link}.\n");
        Write("use/updates.md", "# Updates\n\nText.\n");

        Assert.Equal([problem], Read().Problems);
    }

    [Fact]
    public void APageTheFirstPageDoesNotList_IsAProblem()
    {
        Write("README.md", "# Documentation\n\nNothing yet.\n");
        Write("use/updates.md", "# Updates\n\nText.\n");

        Assert.Equal(["use/updates.md: README.md does not list this page, so nobody finds it."], Read().Problems);
    }

    [Fact]
    public void APageWithoutATitle_IsAProblem()
    {
        Write("README.md", "Nothing yet.\n");

        Assert.Equal(["README.md: a page begins with its title, a heading of the first level."], Read().Problems);
    }

    [Fact]
    public void AFolderWithoutAFirstPage_IsAProblem()
    {
        Directory.CreateDirectory(_repository.File("docs"));

        Assert.Equal(["README.md: the first page of the documentation is missing."], Read().Problems);
    }

    [Fact]
    public void Publish_WritesAFolderForEveryPage_WithTheOthersToGoTo()
    {
        Write("README.md", "# Documentation\n\n## Use\n\n- [Updates](use/updates.md)\n- [Settings](use/settings.md)\n");
        Write("use/updates.md", "# Updates & more\n\nHow *it* works.\n\n## The check\n\nText.\n\n## The download\n\n| A | B |\n|---|---|\n| 1 | 2 |\n");
        Write("use/settings.md", "# Settings\n\nText.\n");
        var target = _repository.File("site");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "left-over.html"), "old");

        DocsSite.Publish(_repository.File("docs"), Read(), target);

        Assert.False(File.Exists(Path.Combine(target, "left-over.html")));
        Assert.True(File.Exists(Path.Combine(target, "index.html")));
        Assert.True(File.Exists(Path.Combine(target, "docs.css")));
        Assert.True(File.Exists(Path.Combine(target, "docs.js")));
        Assert.True(File.Exists(Path.Combine(target, "use", "settings", "index.html")));

        var updates = File.ReadAllText(Path.Combine(target, "use", "updates", "index.html"));
        Assert.DoesNotContain("{{", updates, StringComparison.Ordinal);
        Assert.Contains("<title>Updates &amp; more – Meerkat</title>", updates, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"description\" content=\"How it works.\">", updates, StringComparison.Ordinal);
        Assert.Contains("<div class=\"eyebrow\">docs · use</div>", updates, StringComparison.Ordinal);
        Assert.Contains("href=\"../../docs.css\"", updates, StringComparison.Ordinal);
        Assert.Contains("href=\"../../../favicon.svg\"", updates, StringComparison.Ordinal);
        Assert.Contains("<a class=\"here\" aria-current=\"page\" href=\"../../use/updates/\">Updates</a>", updates, StringComparison.Ordinal);
        Assert.Contains("<li><a href=\"#the-download\">The download</a></li>", updates, StringComparison.Ordinal);
        Assert.Contains("<a class=\"previous\" href=\"../../\"><span>Before</span>Documentation</a>", updates, StringComparison.Ordinal);
        Assert.Contains("<a class=\"next\" href=\"../../use/settings/\"><span>Next</span>Settings</a>", updates, StringComparison.Ordinal);
        Assert.Contains("<div class=\"tbl\"><table>", updates, StringComparison.Ordinal);
        Assert.Contains("/edit/main/docs/use/updates.md\"", updates, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("README.md", "")]
    [InlineData("updates.md", "updates/")]
    [InlineData("use/updates.md", "use/updates/")]
    [InlineData("plugins/README.md", "plugins/")]
    public void UrlOf_IsAFolderOfTheNameOfTheFile(string source, string url) => Assert.Equal(url, DocsSite.UrlOf(source));

    private DocsContent Read() => DocsSite.Read(_repository.File("docs"));

    private void Write(string page, string text)
    {
        var file = Path.Combine(_repository.File("docs"), page.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Meerkat.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The tests do not run from within the repository.");
    }
}
