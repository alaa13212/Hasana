using System.Text.RegularExpressions;

namespace Hasana.Infrastructure.RichText;

/// <summary>Reads the box that starts an item of a checklist, such as <c>[ ]</c> or <c>[x]</c>.</summary>
internal static partial class ChecklistMarks
{
    /// <summary>How many characters of <paramref name="item" />, the text of a list item without its bullet, are its boxes and the space after them; zero without a box or without words after it.</summary>
    public static int LengthIn(string item) => Boxes().Match(item).Length;

    /// <summary>Whether <paramref name="item" />, the text of a list item without its bullet, is boxes and nothing else.</summary>
    public static bool IsOnlyBoxes(string item) => OnlyBoxes().IsMatch(item);

    /// <summary>Where in <paramref name="words" />, the text of a list item, a backslash keeps Markdown from reading its start as a heading, list, quote, line, code block or link definition; null when it reads as words.</summary>
    public static int? EscapeIndexIn(string words)
    {
        Match start = BlockStart().Match(words);
        return start.Success ? start.Groups["before"].Length : null;
    }

    [GeneratedRegex(@"^(?>(?:\[[ \txX]\](?>[ \t]+(?:\r?\n[ \t>]*)?|\r?\n[ \t>]*))+)(?=\S)")]
    private static partial Regex Boxes();

    [GeneratedRegex(@"^(?>\[[ \txX]\](?:[\s>]+|$))+$")]
    private static partial Regex OnlyBoxes();

    [GeneratedRegex(@"^(?:#{1,6}(?=\s|$)|>|[-+*](?=\s|$)|([-_*])[ \t]*(?:\1[ \t]*){2,}(?=\r?\n|$)|`{3,}[^`\r\n]*(?=[\r\n]|$)|~{3,}|(?<before>\[(?:\\.|[^\[\]\\])+\]):|(?<before>\d{1,9})[.)](?=\s|$))")]
    private static partial Regex BlockStart();
}
