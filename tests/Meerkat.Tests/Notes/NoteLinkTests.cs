using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>Links in a note: how they are written, which note they lead to and what a click does.</summary>
public sealed class NoteLinkTests
{
    private readonly InMemoryNoteStore _store = new();
    private readonly FakeOverlayCommands _commands = new();
    private readonly NotesWidgetViewModel _viewModel;

    public NoteLinkTests()
    {
        _store.Write("Ideas", "an idea");
        _store.Write("Work/Plan", "See [[Retro]] and [[Ideas]].");
        _store.Write("Work/Retro", "what went well");
        _store.Write("Private/Retro", "another retro");
        _viewModel = new NotesWidgetViewModel(
            _store,
            new NotesSettingsSource(new InMemoryWidgetSettingsStore()),
            new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)),
            _commands);
        _viewModel.Start();
    }

    [Fact]
    public void ALine_HasLinksToNotesAndToWebsites()
    {
        var runs = MarkdownInline.Parse("See [[Plan]], [the docs](https://example.org/docs) and https://example.org/a.");

        Assert.Equal(["See ", "Plan", ", ", "the docs", " and ", "https://example.org/a", "."], runs.Select(run => run.Text));
        Assert.Equal(new NoteLink(LinkKind.Note, "Plan"), runs[1].Link);
        Assert.Equal(new NoteLink(LinkKind.Web, "https://example.org/docs"), runs[3].Link);
        Assert.Equal(new NoteLink(LinkKind.Web, "https://example.org/a"), runs[5].Link);
        Assert.All(new[] { runs[0], runs[2], runs[4], runs[6] }, run => Assert.Null(run.Link));
    }

    [Theory]
    [InlineData("[[Plan]]", "Plan", null, "Plan")]
    [InlineData("[[Work/Plan]]", "Work/Plan", null, "Plan")]
    [InlineData("[[ Plan | the plan ]]", "Plan", null, "the plan")]
    [InlineData("[[Plan#Next steps]]", "Plan", "Next steps", "Plan")]
    [InlineData("[[Work/Plan#Next steps|what comes next]]", "Work/Plan", "Next steps", "what comes next")]
    public void ALinkToANote_NamesTheNoteAHeadingAndItsText(string written, string target, string? heading, string shown)
    {
        var run = Assert.Single(MarkdownInline.Parse(written));

        Assert.Equal(new NoteLink(LinkKind.Note, target, heading), run.Link);
        Assert.Equal(shown, run.Text);
    }

    [Theory]
    [InlineData("[[ ]]")]
    [InlineData("[[|text]]")]
    [InlineData("[text](ftp://example.org)")]
    [InlineData("[text](example.org)")]
    [InlineData("`[[Plan]] https://example.org`")]
    [InlineData("xhttps://example.org")]
    public void WhatIsNoLink_StaysWhatWasWritten(string written) =>
        Assert.All(MarkdownInline.Parse(written), run => Assert.Null(run.Link));

    [Theory]
    [InlineData("(https://example.org/a)", "https://example.org/a")]
    [InlineData("https://example.org/a?b=1&c=2, and", "https://example.org/a?b=1&c=2")]
    [InlineData("https://en.wikipedia.org/wiki/Meerkat_(film).", "https://en.wikipedia.org/wiki/Meerkat_(film)")]
    [InlineData("\"https://example.org/a\"!", "https://example.org/a")]
    public void AnAddressInASentence_EndsBeforeItsPunctuation(string written, string address)
    {
        var run = Assert.Single(MarkdownInline.Parse(written), run => run.Link is not null);

        Assert.Equal(address, run.Link!.Target);
        Assert.Equal(written, string.Concat(MarkdownInline.Parse(written).Select(run => run.Text)));
    }

    [Fact]
    public void ALinkInBoldText_IsBoth()
    {
        var runs = MarkdownInline.Parse("**ask [[Ada]] first** and *read [it](https://example.org)*");

        Assert.Equal(["ask ", "Ada", " first", " and ", "read ", "it"], runs.Select(run => run.Text));
        Assert.Equal((InlineStyle.Bold, LinkKind.Note), (runs[1].Style, runs[1].Link!.Kind));
        Assert.Equal((InlineStyle.Italic, LinkKind.Web), (runs[5].Style, runs[5].Link!.Kind));
    }

    [Fact]
    public void ATitle_IsLookedForNextToTheOpenNoteFirst()
    {
        string[] names = ["Ideas", "Work/Plan", "Work/Retro", "Private/Retro"];

        Assert.Equal("Work/Retro", new NoteLinks(names, "Work/Plan").Resolve("Retro"));
        Assert.Equal("Private/Retro", new NoteLinks(names, "Private/Diary").Resolve("retro"));
        Assert.Equal("Ideas", new NoteLinks(names, "Work/Plan").Resolve("Ideas"));
        Assert.Equal("Private/Retro", new NoteLinks(names, "Work/Plan").Resolve("/Private/Retro/"));
        Assert.Null(new NoteLinks(names, "Work/Plan").Resolve("Budget"));
        Assert.Null(new NoteLinks(names, "Work/Plan").Resolve("Work/Ideas"));
        Assert.Null(new NoteLinks(names, "Work/Plan").Resolve("  "));
        Assert.Null(NoteLinks.None.Resolve("Ideas"));
    }

    [Fact]
    public void ANote_IsNamedByItsTitleUnlessThatLeadsElsewhere()
    {
        var links = new NoteLinks(["Ideas", "Work/Plan", "Work/Retro", "Private/Retro"], "Work/Plan");

        Assert.Equal("Ideas", links.Write("Ideas"));
        Assert.Equal("Retro", links.Write("Work/Retro"));
        Assert.Equal("Private/Retro", links.Write("Private/Retro"));
    }

    [Fact]
    public void ANoteThatIsNotThere_IsPlacedNextToTheOpenOne()
    {
        var links = new NoteLinks(["Work/Plan"], "Work/Plan");

        Assert.Equal("Work/Budget", links.Place("Budget"));
        Assert.Equal("Private/Budget", links.Place("Private/Budget"));
        Assert.Equal("Budget", new NoteLinks([], "Ideas").Place("Budget"));
        // A title that starts with a dot is one no note can have, on any system.
        Assert.Null(links.Place(".git"));
    }

    [Theory]
    [InlineData("the docs", "https://example.org/docs", "[the docs](https://example.org/docs)")]
    [InlineData(" the docs ", " https://example.org/docs\n", "[the docs](https://example.org/docs)")]
    [InlineData("the docs", "not an address", "not an address")]
    [InlineData("the docs", "ftp://example.org", "ftp://example.org")]
    [InlineData("the docs", "https://example.org/a b", "https://example.org/a b")]
    [InlineData("https://old.example.org", "https://example.org", "https://example.org")]
    [InlineData("[[Plan]]", "https://example.org", "https://example.org")]
    [InlineData("two\nlines", "https://example.org", "https://example.org")]
    public void AnAddressPastedOverWords_MakesThemALink(string selected, string pasted, string written) =>
        Assert.Equal(written, NoteLink.PasteOver(selected, pasted));

    [Fact]
    public void TheWidget_KnowsTheNotesSeenFromTheOpenOne()
    {
        Assert.True(_viewModel.Open("Work/Plan"));
        Assert.Equal("Work/Retro", _viewModel.Links.Resolve("Retro"));
        var before = _viewModel.Links;

        // Only a note that comes or goes, or another note being open, changes where links lead.
        _store.ChangeExternally("Ideas", "changed");
        Assert.Same(before, _viewModel.Links);

        Assert.True(_viewModel.Open("Private/Retro"));
        Assert.Equal("Private/Retro", _viewModel.Links.Resolve("Retro"));

        _store.ChangeExternally("Private/Budget", "numbers");
        Assert.Equal("Private/Budget", _viewModel.Links.Resolve("Budget"));
    }

    [Fact]
    public void FollowingALink_OpensTheNote()
    {
        Assert.True(_viewModel.Open("Work/Plan"));

        Assert.True(_viewModel.Follow(new NoteLink(LinkKind.Note, "Retro")));

        Assert.Equal(("Retro", "what went well"), (_viewModel.Title, string.Concat(_viewModel.Blocks.SelectMany(block => block.Lines).Select(line => line.Text))));
        Assert.Empty(_commands.OpenedUrls);
    }

    [Fact]
    public void FollowingALinkToTheScratchpad_OpensIt()
    {
        Assert.True(_viewModel.Open("Work/Plan"));

        Assert.True(_viewModel.Follow(new NoteLink(LinkKind.Note, NotesWidgetViewModel.ScratchpadName)));

        Assert.True(_viewModel.IsScratchpad);
    }

    [Fact]
    public void FollowingALinkToANoteThatIsNotThere_CreatesIt()
    {
        Assert.True(_viewModel.Open("Work/Plan"));

        Assert.True(_viewModel.Follow(new NoteLink(LinkKind.Note, "Budget")));

        Assert.Equal(string.Empty, _store.Read("Work/Budget"));
        Assert.Equal("Budget", _viewModel.Title);
        Assert.False(_viewModel.HasError);
        Assert.Equal("Work/Budget", _viewModel.Links.Resolve("Budget"));
    }

    [Fact]
    public void ALinkWithATitleNoFileCanHave_CreatesNothing()
    {
        Assert.True(_viewModel.Open("Work/Plan"));
        var notes = _store.List().Count;

        Assert.False(_viewModel.Follow(new NoteLink(LinkKind.Note, ".git")));

        Assert.True(_viewModel.HasError);
        Assert.Equal(notes, _store.List().Count);
        Assert.Equal("Plan", _viewModel.Title);
    }

    [Fact]
    public void FollowingALinkToAWebsite_OpensTheBrowser()
    {
        Assert.True(_viewModel.Follow(new NoteLink(LinkKind.Web, "https://example.org/docs")));
        Assert.Equal([new Uri("https://example.org/docs")], _commands.OpenedUrls);

        // Only what a browser opens: a link is text someone else may have written.
        Assert.False(_viewModel.Follow(new NoteLink(LinkKind.Web, "file:///C:/Windows/System32/calc.exe")));
        Assert.False(_viewModel.Follow(new NoteLink(LinkKind.Web, "javascript:alert(1)")));
        Assert.Single(_commands.OpenedUrls);
    }

    [Fact]
    public void ANoteInNoFolder_IsNamedFromTheTopWhereItsTitleLeadsElsewhere()
    {
        var links = new NoteLinks(["Retro", "Work/Plan", "Work/Retro"], "Work/Plan");

        Assert.Equal("/Retro", links.Write("Retro"));
        Assert.Equal("Retro", links.Resolve("/Retro"));
        Assert.Equal("Work/Retro", links.Resolve("Retro"));
        Assert.Equal("Budget", links.Place("/Budget"));
        Assert.Equal("Retro", NoteLink.Title("/Retro"));
    }

    [Fact]
    public void Retarget_KeepsTheHeadingTheTextAndWhatIsCode()
    {
        const string Text = "See [[Old]], [[ Old #Next|what comes next ]] and [[Other]].\r\n`[[Old]]` stays.\n```\n[[Old]]\n```\n[[Old|old]]";

        var rewritten = NoteLinks.Retarget(Text, target => target == "Old" ? "Work/New" : null);

        Assert.Equal(
            "See [[Work/New]], [[ Work/New #Next|what comes next ]] and [[Other]].\r\n`[[Old]]` stays.\n```\n[[Old]]\n```\n[[Work/New|old]]",
            rewritten);
        Assert.Equal(Text, NoteLinks.Retarget(Text, _ => null));
    }

    [Fact]
    public void RenamingANote_RenamesItInTheLinksToIt()
    {
        _store.Write("Ideas", "Look at [[Plan]] and [[Work/Plan#Goals|the goals]], not at [[Retro]].");
        Assert.True(_viewModel.Open("Work/Plan"));

        Assert.True(_viewModel.Rename("Roadmap"));

        Assert.Equal("Look at [[Roadmap]] and [[Roadmap#Goals|the goals]], not at [[Retro]].", _store.Read("Ideas"));
        Assert.False(_viewModel.HasError);
    }

    [Fact]
    public void RenamingTheOpenNote_KeepsTheLinksInItLeadingWhereTheyLed()
    {
        _store.Write("Work/Plan", "See [[Plan]] and [[Retro]].");
        Assert.True(_viewModel.Open("Work/Plan"));

        Assert.True(_viewModel.Rename("Roadmap"));

        Assert.Equal("See [[Roadmap]] and [[Retro]].", _store.Read("Work/Roadmap"));
        Assert.Equal("See [[Roadmap]] and [[Retro]].", string.Concat(_viewModel.Blocks.SelectMany(block => block.Lines).Select(line => line.Text)));
    }

    [Fact]
    public void MovingANote_LeavesALinkByTitleAndShortensOneByPath()
    {
        _store.Write("Ideas", "[[Plan]] and [[Work/Plan]]");

        Assert.True(_viewModel.Move("Work/Plan", isFolder: false, "Private"));

        Assert.Equal("[[Plan]] and [[Plan]]", _store.Read("Ideas"));
    }

    [Fact]
    public void MovingANote_NamesTheFoldersWhereItsTitleAloneWouldLeadElsewhere()
    {
        // In "Work", "Retro" is the note next to the plan; once the plan is in "Private" it would be the other one.
        Assert.True(_viewModel.Move("Work/Plan", isFolder: false, "Private"));

        Assert.Equal("See [[Work/Retro]] and [[Ideas]].", _store.Read("Private/Plan"));
    }

    [Fact]
    public void RenamingAFolder_RewritesTheLinksThatNameIt_TheShortestWayThatLeadsThere()
    {
        _store.Write("Ideas", "[[Work/Plan]], [[Work/Retro|retro]] and [[Plan]]");
        _viewModel.BeginRenameFolder("Work");

        Assert.True(_viewModel.RenameFolder("Work", "Job"));

        Assert.Equal("[[Plan]], [[Job/Retro|retro]] and [[Plan]]", _store.Read("Ideas"));
        Assert.Equal("See [[Retro]] and [[Ideas]].", _store.Read("Job/Plan"));
    }

    [Fact]
    public void MovingAFolder_RewritesTheLinksThatNameIt()
    {
        _store.Write("Ideas", "[[Work/Plan]] and [[Work/Retro]]");

        Assert.True(_viewModel.Move("Work", isFolder: true, "Private"));

        Assert.Equal("[[Plan]] and [[Private/Work/Retro]]", _store.Read("Ideas"));
    }

    [Fact]
    public void ARename_WritesOnlyTheNotesWhoseLinksChange()
    {
        _store.Now = new DateTime(2026, 11, 28, 9, 0, 0);
        Assert.True(_viewModel.Open("Ideas"));

        Assert.True(_viewModel.Rename("Thoughts"));

        Assert.Equal("See [[Retro]] and [[Thoughts]].", _store.Read("Work/Plan"));
        Assert.Equal(_store.Now, _store.List().Single(note => note.Name == "Work/Plan").LastModified);
        Assert.Equal(new DateTime(2026, 11, 27, 15, 42, 0), _store.List().Single(note => note.Name == "Work/Retro").LastModified);
    }

    [Fact]
    public void Find_GivesTheLinksToNotesWithTheirLines()
    {
        const string Text = "See [[Plan]] and [[Work/Retro#Next|retro]].\r\n`[[Code]]` and [docs](https://example.org)\n```\n[[Fenced]]\n```\n- [ ] ask [[Ada]]";

        Assert.Equal(
            [("Plan", "See [[Plan]] and [[Work/Retro#Next|retro]]."), ("Work/Retro", "See [[Plan]] and [[Work/Retro#Next|retro]]."), ("Ada", "- [ ] ask [[Ada]]")],
            NoteLinks.Find(Text));
        Assert.Empty(NoteLinks.Find("no link [here]"));
    }

    [Fact]
    public void TheOpenNote_KnowsTheNotesThatLinkToIt()
    {
        _store.Write("Ideas", "nothing yet\n- [ ] read [[Work/Retro]] again\nand [[Work/Retro]] once more");
        _store.Write(NotesWidgetViewModel.ScratchpadName, "## Tasks\n\n- [ ] prepare [[Private/Retro]]\n");

        Assert.True(_viewModel.Open("Work/Retro"));

        Assert.Equal(
            [new Backlink("Ideas", "Ideas", string.Empty, "read [[Work/Retro]] again"), new Backlink("Work/Plan", "Plan", "Work", "See [[Retro]] and [[Ideas]].")],
            _viewModel.Backlinks);
        Assert.Equal("Linked from 2 notes", _viewModel.BacklinksTitle);
        Assert.True(_viewModel.HasBacklinks);

        // The other note with this title is linked from the scratchpad only.
        Assert.True(_viewModel.Open("Private/Retro"));
        Assert.Equal([new Backlink(NotesWidgetViewModel.ScratchpadName, "Scratchpad", string.Empty, "prepare [[Private/Retro]]")], _viewModel.Backlinks);
        Assert.Equal("Linked from 1 note", _viewModel.BacklinksTitle);

        Assert.True(_viewModel.Open("Work/Plan"));
        Assert.Empty(_viewModel.Backlinks);
        Assert.False(_viewModel.HasBacklinks);
    }

    [Fact]
    public void TheNotesThatLinkToTheOpenOne_FollowWhatIsWrittenElsewhere()
    {
        Assert.True(_viewModel.Open("Ideas"));
        Assert.Equal(["Work/Plan"], _viewModel.Backlinks.Select(note => note.Name));
        var before = _viewModel.Backlinks;

        // Writing in the open note changes nothing about who links to it.
        _store.Now = _store.Now.AddMinutes(1);
        _store.ChangeExternally("Ideas", "an idea, and another");
        Assert.Same(before, _viewModel.Backlinks);

        _store.Now = _store.Now.AddMinutes(1);
        _store.ChangeExternally("Work/Retro", "what went well, see [[Ideas]]");
        Assert.Equal(["Work/Plan", "Work/Retro"], _viewModel.Backlinks.Select(note => note.Name));

        _store.Now = _store.Now.AddMinutes(1);
        _store.ChangeExternally("Work/Plan", "See [[Retro]].");
        Assert.Equal(["Work/Retro"], _viewModel.Backlinks.Select(note => note.Name));
    }

    [Fact]
    public void ANoteThatLinksToTheOpenOne_IsOpenedFromThere()
    {
        Assert.True(_viewModel.Open("Ideas"));

        _viewModel.OpenBacklinkCommand.Execute(_viewModel.Backlinks[0]);

        Assert.Equal("Plan", _viewModel.Title);
        Assert.Empty(_viewModel.Backlinks);
    }

    [Fact]
    public void APreview_ShowsHowANoteBeginsWithoutTheSignsOfMarkdown()
    {
        var longLine = new string('x', 120);
        var notes = new Dictionary<string, string?>
        {
            ["Work/Retro"] = $"# What went well\r\n\r\n- the release was on time\n- [x] tests are green\n## Next\n```\ncode\n```\n{longLine}\nsix\nseven\neight",
            ["Ideas"] = string.Empty,
        };
        var links = new NoteLinks(["Work/Retro", "Ideas", "Work/Plan", "Gone"], "Work/Plan", name => name == "Gone" ? throw new IOException("locked") : notes.GetValueOrDefault(name));

        var preview = links.Preview("Retro")!;
        Assert.Equal(("Work/Retro", "Retro", "Work"), (preview.Name, preview.Title, preview.Folder));
        Assert.Equal(
            $"What went well\nthe release was on time\ntests are green\nNext\ncode\n{new string('x', 90)}…",
            preview.Text);

        Assert.Equal(new NotePreview("Ideas", "Ideas", string.Empty, string.Empty), links.Preview("Ideas"));
        Assert.Null(links.Preview("Budget"));
        Assert.Null(links.Preview("Gone"));
        Assert.Null(new NoteLinks(["Ideas"], "Work/Plan").Preview("Ideas"));
    }

    [Fact]
    public void TheWidget_LetsALinkShowHowItsNoteBegins()
    {
        Assert.True(_viewModel.Open("Work/Plan"));

        Assert.Equal("what went well", _viewModel.Links.Preview("Retro")?.Text);
    }
}
