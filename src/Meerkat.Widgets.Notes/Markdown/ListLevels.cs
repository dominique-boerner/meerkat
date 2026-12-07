using System.Text.RegularExpressions;

namespace Meerkat.Widgets.Notes.Markdown;

/// <summary>What moving list items in or out made of a text and of the selection in it.</summary>
public sealed record ListShift(string Text, int SelectionStart, int SelectionEnd);

/// <summary>
/// The levels of a list: an item that is indented further than the one above it is an item of that one.
/// How far a level is indented is up to who wrote the note, two spaces, four or a tab, so a level is told
/// from the items above and not counted in spaces.
/// </summary>
public static partial class ListLevels
{
    /// <summary>The deepest level that is shown as one of its own; what is deeper is shown there too.</summary>
    public const int Deepest = 3;

    /// <summary>What Tab adds in front of an item, which is where the text of the item above starts.</summary>
    public const string Step = "  ";

    private const int TabWidth = 4;

    /// <summary>The level of each line of a block, 0 for what is not indented.</summary>
    public static IReadOnlyList<int> Of(IReadOnlyList<string> lines)
    {
        var levels = new int[lines.Count];

        // How far the items are indented that the current line may belong to, the outermost first.
        var open = new List<int>();
        for (var index = 0; index < lines.Count; index++)
        {
            var width = IndentWidth(lines[index]);
            if (!IsItem(lines[index]))
            {
                // Text that is indented goes on with the item above it; other text ends the list.
                if (width == 0)
                {
                    open.Clear();
                }

                levels[index] = Math.Min(Math.Max(0, open.Count - 1), Deepest);
                continue;
            }

            while (open.Count > 0 && width < open[^1])
            {
                open.RemoveAt(open.Count - 1);
            }

            if (open.Count == 0 || width > open[^1])
            {
                open.Add(width);
            }

            levels[index] = Math.Min(open.Count - 1, Deepest);
        }

        return levels;
    }

    /// <summary>
    /// Moves the list items the selection touches one level in, or out. Null if nothing can be moved: no
    /// item is touched, the first of them has no item above it to belong to or would end up deeper than
    /// one level below that, or nothing is indented that could move out.
    /// </summary>
    /// <param name="text">The source of a block, lines separated by "\n".</param>
    public static ListShift? Shift(string text, int selectionStart, int selectionEnd, bool outwards)
    {
        var lines = text.Split('\n');
        var (start, end) = (Math.Clamp(Math.Min(selectionStart, selectionEnd), 0, text.Length), Math.Clamp(Math.Max(selectionStart, selectionEnd), 0, text.Length));
        var first = LineAt(lines, start);

        // A selection that ends at the start of a line does not hold that line.
        var last = Math.Max(first, LineAt(lines, end > start && text[end - 1] == '\n' ? end - 1 : end));
        var items = Enumerable.Range(first, last - first + 1).Where(index => IsItem(lines[index])).ToList();
        if (items.Count == 0 || (!outwards && !CanMoveIn(lines, items[0])))
        {
            return null;
        }

        var changed = false;
        var (offset, newOffset) = (0, 0);
        var (newStart, newEnd) = (start, end);
        var result = new string[lines.Length];
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var moved = !items.Contains(index) ? line
                : outwards ? MoveOut(line)
                : Step + line;
            var delta = moved.Length - line.Length;
            changed |= delta != 0;

            // The caret stays with the character it was at, and never leaves its line to the front.
            if (start >= offset && start <= offset + line.Length)
            {
                newStart = newOffset + Math.Max(0, start - offset + delta);
            }

            if (end >= offset && end <= offset + line.Length)
            {
                newEnd = newOffset + Math.Max(0, end - offset + delta);
            }

            result[index] = moved;
            offset += line.Length + 1;
            newOffset += moved.Length + 1;
        }

        return changed ? new ListShift(string.Join('\n', result), newStart, newEnd) : null;
    }

    /// <summary>True for a line that is an item of a list, with or without a box to check.</summary>
    public static bool IsItem(string line) => ItemPattern().IsMatch(line);

    /// <summary>How far a line is indented, a tab counting as four spaces.</summary>
    public static int IndentWidth(string line)
    {
        var width = 0;
        foreach (var character in line)
        {
            if (character == ' ')
            {
                width++;
            }
            else if (character == '\t')
            {
                width += TabWidth;
            }
            else
            {
                break;
            }
        }

        return width;
    }

    // An item belongs to the item above it, so there has to be one, and it may go one level below it at most.
    private static bool CanMoveIn(string[] lines, int index)
    {
        var above = Enumerable.Range(0, index).LastOrDefault(candidate => IsItem(lines[candidate]), -1);
        return above >= 0
            && IndentWidth(lines[index]) <= IndentWidth(lines[above])
            && Of(lines)[index] < Deepest;
    }

    private static string MoveOut(string line) =>
        line.StartsWith('\t') ? line[1..]
        : line.StartsWith(Step, StringComparison.Ordinal) ? line[Step.Length..]
        : line.StartsWith(' ') ? line[1..]
        : line;

    private static int LineAt(string[] lines, int position)
    {
        var offset = 0;
        for (var index = 0; index < lines.Length; index++)
        {
            if (position <= offset + lines[index].Length)
            {
                return index;
            }

            offset += lines[index].Length + 1;
        }

        return lines.Length - 1;
    }

    [GeneratedRegex(@"^\s*[-*+] ")]
    private static partial Regex ItemPattern();
}
