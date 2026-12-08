using Meerkat.Tests.Docker;
using Meerkat.Widgets.Notes.Markdown;
using Meerkat.Widgets.Notes.Settings;
using Meerkat.Widgets.Notes.ViewModels;

namespace Meerkat.Tests.Notes;

/// <summary>The notes on offer while a link is typed: when they are shown, which ones and what choosing one writes.</summary>
public sealed class LinkPickerTests
{
    private static readonly string[] Names = ["Work/Roadmap", "Ideas", "Work/Retro", "Private/Road trip", "Private/Retro", "Scratchpad"];

    [Theory]
    [InlineData("See [[", 6, 4, "")]
    [InlineData("See [[Ro", 8, 4, "Ro")]
    [InlineData("See [[Road trip", 15, 4, "Road trip")]
    [InlineData("See [[Road]] and more", 8, 4, "Ro")]
    [InlineData("[[Work/Pl", 9, 0, "Work/Pl")]
    [InlineData("a [[b]] c [[d", 13, 10, "d")]
    public void ALinkBeingTyped_IsFoundAtTheCaret(string text, int caret, int start, string query) =>
        Assert.Equal((start, query), LinkPicker.QueryAt(text, caret));

    [Theory]
    [InlineData("See [[Road]] and more", 12)]
    [InlineData("See [[Road]] and more", 15)]
    [InlineData("See [Road", 9)]
    [InlineData("See [[Road|the", 14)]
    [InlineData("See [[Road#Next", 15)]
    [InlineData("See [[\nRoad", 11)]
    [InlineData("`[[Ro` x", 7)]
    [InlineData("", 0)]
    [InlineData("[", 1)]
    public void WhereNoLinkIsBeingTyped_NothingIsFound(string text, int caret) =>
        Assert.Null(LinkPicker.QueryAt(text, caret));

    [Fact]
    public void WithoutAnythingTyped_TheNotesComeAsGivenWithoutTheOpenOne()
    {
        var found = LinkPicker.Suggest(Names, "Ideas", string.Empty);

        Assert.Equal(["Work/Roadmap", "Work/Retro", "Private/Road trip", "Private/Retro", "Scratchpad"], found.Select(note => note.Name));
        Assert.Equal(("Roadmap", "Work", false), (found[0].Title, found[0].Folder, found[0].IsNew));
    }

    [Fact]
    public void WhatFitsBest_ComesFirst()
    {
        // Starts with it, has it as a word, has it somewhere, has its letters in this order.
        string[] names = ["Fast road", "Broad", "Road trip", "Read on a day", "Road", "Other"];

        var found = LinkPicker.Suggest(names, "Ideas", "road");

        Assert.Equal(["Road", "Road trip", "Fast road", "Broad", "Read on a day"], found.Select(note => note.Name));
    }

    [Fact]
    public void TheFolder_IsLookedAtToo()
    {
        var found = LinkPicker.Suggest(Names, "Ideas", "priv");

        Assert.Equal(["Private/Road trip", "Private/Retro", "priv"], found.Select(note => note.Name));
    }

    [Fact]
    public void ATitleNoNoteHas_OffersToCreateItNextToTheOpenNote()
    {
        var found = LinkPicker.Suggest(Names, "Work/Roadmap", "Ret");
        Assert.Equal(new LinkSuggestion("Work/Ret", "Ret", "Work", IsNew: true), found[^1]);
        Assert.Equal(["Work/Retro", "Private/Retro", "Work/Ret"], found.Select(note => note.Name));

        // Not for a title a note has, and not for one no file can have.
        Assert.DoesNotContain(LinkPicker.Suggest(Names, "Work/Roadmap", "retro"), note => note.IsNew);
        Assert.Empty(LinkPicker.Suggest(Names, "Work/Roadmap", ".git"));
        Assert.DoesNotContain(LinkPicker.Suggest(Names, "Work/Roadmap", " "), note => note.IsNew);
    }

    [Fact]
    public void NoMoreThanAFewNotes_AreOffered()
    {
        var names = Enumerable.Range(1, 30).Select(number => $"Note {number}").ToList();

        Assert.Equal(LinkPicker.Limit, LinkPicker.Suggest(names, "Ideas", string.Empty).Count);
        Assert.Equal(LinkPicker.Limit + 1, LinkPicker.Suggest(names, "Ideas", "Note").Count);
    }

    [Theory]
    [InlineData("See [[Ro", 4, 8, "See [[Roadmap]]", 15)]
    [InlineData("See [[Ro]] now", 4, 8, "See [[Roadmap]] now", 15)]
    [InlineData("See [[Ro and more", 4, 8, "See [[Roadmap]] and more", 15)]
    [InlineData("[[", 0, 2, "[[Roadmap]]", 11)]
    public void ChoosingANote_WritesTheLinkAndPutsTheCaretAfterIt(string text, int start, int caret, string written, int caretAfter) =>
        Assert.Equal((written, caretAfter), LinkPicker.Insert(text, start, caret, "Roadmap"));

    [Fact]
    public void TheWidget_OffersTheNotesChangedLastFirstAndCreatesTheOneAskedFor()
    {
        var store = new InMemoryNoteStore();
        store.Write("Work/Roadmap", "the plan");
        store.Now = store.Now.AddHours(1);
        store.Write("Work/Retro", "what went well");
        store.Now = store.Now.AddHours(1);
        store.Write("Private/Retro", "another one");
        var viewModel = new NotesWidgetViewModel(store, new NotesSettingsSource(new InMemoryWidgetSettingsStore()), new ManualTimeProvider(new DateTime(2026, 11, 27, 15, 42, 0)));
        viewModel.Start();
        Assert.True(viewModel.Open("Work/Roadmap"));

        Assert.Equal(["Retro", "Retro", "Scratchpad"], viewModel.SuggestLinks(string.Empty).Select(note => note.Title));
        Assert.Equal("Scratchpad", viewModel.ChooseLink(viewModel.SuggestLinks("scratch")[0]));

        // A note next to the open one is named by its title, another one with the same title by its folders.
        Assert.Equal("Retro", viewModel.ChooseLink(viewModel.SuggestLinks("retro")[1]));
        Assert.Equal("Private/Retro", viewModel.ChooseLink(viewModel.SuggestLinks("retro")[0]));

        var create = Assert.Single(viewModel.SuggestLinks("Budget"));
        Assert.True(create.IsNew);
        Assert.Equal("Budget", viewModel.ChooseLink(create));
        Assert.Equal(string.Empty, store.Read("Work/Budget"));
        Assert.Equal("Roadmap", viewModel.Title);

        // The scratchpad and the archive are Meerkat's own and are not created by a link.
        Assert.True(viewModel.Open("Private/Retro"));
        Assert.True(viewModel.Rename("Solo"));
        Assert.True(viewModel.Move("Private/Solo", isFolder: false, string.Empty));
        Assert.DoesNotContain(viewModel.SuggestLinks(NotesWidgetViewModel.ArchiveName), note => note.IsNew);
    }
}
