using Meerkat.Widgets.Notes.Markdown;

namespace Meerkat.Tests.Notes;

public sealed class ListLevelsTests
{
    [Fact]
    public void AnItemThatIsIndentedFurther_IsOneLevelBelowTheItemAboveIt()
    {
        Assert.Equal([0, 1, 2, 1, 0], ListLevels.Of(["- a", "  - b", "    - c", "  - d", "- e"]));
    }

    // Two spaces, four or a tab: a level is told from the items above, not counted in spaces.
    [Theory]
    [InlineData("    ")]
    [InlineData("\t")]
    [InlineData("   ")]
    public void HowFarALevelIsIndented_IsUpToTheWriter(string indent)
    {
        Assert.Equal([0, 1, 2, 0], ListLevels.Of(["- a", indent + "- b", indent + indent + "- c", "- d"]));
    }

    [Fact]
    public void TasksAndTimedItems_HaveLevelsLikeAnyItem()
    {
        Assert.Equal([0, 1, 1], ListLevels.Of(["- [ ] ship it", "  - [x] write the notes", "  - 15:42 asked Sam"]));
    }

    [Fact]
    public void AnItemThatGoesBackToAnIndentationInBetween_IsBelowTheItemItIsIndentedFurtherThan()
    {
        Assert.Equal([0, 1, 1], ListLevels.Of(["- a", "    - b", "  - c"]));
    }

    [Fact]
    public void WhatIsDeeperThanTheDeepestLevel_IsShownThere()
    {
        Assert.Equal([0, 1, 2, 3, 3, 3], ListLevels.Of(["- a", " - b", "  - c", "   - d", "    - e", "     - f"]));
    }

    [Fact]
    public void IndentedText_GoesOnWithTheItemAboveIt_AndOtherTextEndsTheList()
    {
        Assert.Equal([0, 1, 1, 0, 0], ListLevels.Of(["- a", "  - b", "    more of b", "text", "  - c"]));
    }

    [Fact]
    public void AListThatStartsIndented_StartsAtTheFirstLevel()
    {
        Assert.Equal([0, 1], ListLevels.Of(["  - a", "    - b"]));
    }

    [Fact]
    public void MovingIn_PutsTheItemBelowTheOneAboveItAndTakesTheCaretAlong()
    {
        var shifted = ListLevels.Shift("- a\n- b", 7, 7, outwards: false);

        Assert.Equal(new ListShift("- a\n  - b", 9, 9), shifted);
    }

    [Fact]
    public void MovingOut_TakesOneLevelAway_WhetherItIsSpacesOrATab()
    {
        Assert.Equal(new ListShift("- a\n- b", 7, 7), ListLevels.Shift("- a\n  - b", 9, 9, outwards: true));
        Assert.Equal(new ListShift("- a\n- b", 7, 7), ListLevels.Shift("- a\n\t- b", 8, 8, outwards: true));
        Assert.Equal("- a\n  - b", ListLevels.Shift("- a\n    - b", 11, 11, outwards: true)!.Text);
    }

    [Fact]
    public void ASelection_MovesEveryItemItTouches_AndStaysOnTheSameText()
    {
        // From the "b" to the "c"; the line after the selection stays.
        var shifted = ListLevels.Shift("- a\n- b\n- c\n- d", 6, 11, outwards: false);

        Assert.Equal(new ListShift("- a\n  - b\n  - c\n- d", 8, 15), shifted);
    }

    [Fact]
    public void ASelectionThatEndsAtTheStartOfALine_DoesNotMoveThatLine()
    {
        Assert.Equal("- a\n  - b\n- c", ListLevels.Shift("- a\n- b\n- c", 4, 8, outwards: false)!.Text);
    }

    [Fact]
    public void TheCaretInFrontOfAnItem_DoesNotLeaveItsLineWhenTheItemMovesOut()
    {
        Assert.Equal(new ListShift("- a\n- b", 4, 4), ListLevels.Shift("- a\n  - b", 5, 5, outwards: true));
    }

    [Theory]
    [InlineData("- a\n- b", 0, false)] // the first item has none above it to belong to
    [InlineData("- a\n  - b", 9, false)] // already one level below the item above it
    [InlineData("text\n- a", 7, false)] // the text above is no item
    [InlineData("just text", 3, false)]
    [InlineData("just text", 3, true)]
    [InlineData("- a\n- b", 7, true)] // nothing to move out
    [InlineData("- a\n - b\n  - c\n   - d\n   - e", 27, false)] // deeper than the deepest level that is shown
    public void WhereNothingCanBeMoved_NothingIsReturned(string text, int caret, bool outwards)
    {
        Assert.Null(ListLevels.Shift(text, caret, caret, outwards));
    }
}
