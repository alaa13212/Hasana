using System.Text.RegularExpressions;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for text put into Markdown.</summary>
public static partial class MarkdownTextExtensions
{
    private const char CODE_FENCE = '`';

    private const int MIN_FENCE_LENGTH = 3;

    private const string SPECIALS = "\\`*_[]<>#~|";

    private static readonly char[] LINK_TEXT_SPECIALS = ['\\', '[', ']', '`', '<', '|'];

    /// <summary><paramref name="text" /> on one line, with the characters that would end or break a Markdown link's text escaped.</summary>
    public static string EscapeMarkdownLinkText(this string text)
    {
        string line = text.ReplaceLineEndings(" ");
        return line.IndexOfAny(LINK_TEXT_SPECIALS) < 0 ? line : string.Concat(line.Select(character => LINK_TEXT_SPECIALS.Contains(character) ? $"\\{character}" : character.ToString()));
    }

    /// <summary><paramref name="text" /> with the characters that format words in Markdown escaped.</summary>
    public static string EscapeMarkdown(this string text) => string.Concat(text.Select(character => SPECIALS.Contains(character) ? $"\\{character}" : character.ToString()));

    /// <summary>The Markdown <paramref name="text" /> with every opening bracket not escaped yet escaped, so none starts a link.</summary>
    public static string EscapeOpeningBrackets(this string text) => EscapeOrOpeningBracket().Replace(text, found => found.Value == "[" ? "\\[" : found.Value);

    /// <summary><paramref name="text" /> as one paragraph of Markdown that shows it as it was typed, on one line.</summary>
    public static string ToMarkdownLine(this string text)
    {
        string line = text.ReplaceLineEndings(" ").Trim().EscapeMarkdown().Replace("&", "\\&");
        return BlockMark().Replace(line, "${number}\\${mark}");
    }

    /// <summary><paramref name="text" /> as a block of code, which shows it as it was typed.</summary>
    public static string ToCodeBlock(this string text)
    {
        int longest = 0;
        int run = 0;
        foreach (char character in text)
        {
            run = character == CODE_FENCE ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        string fence = new(CODE_FENCE, Math.Max(MIN_FENCE_LENGTH, longest + 1));
        return $"{fence}\n{text}\n{fence}";
    }

    /// <summary>An escaped character, or an opening bracket.</summary>
    [GeneratedRegex(@"\\.|\[", RegexOptions.Singleline)]
    private static partial Regex EscapeOrOpeningBracket();

    /// <summary>What at the start of a line makes it a list item, a rule or the underline of a heading.</summary>
    [GeneratedRegex(@"^(?<number>\d*)(?<mark>[-+=.)])")]
    private static partial Regex BlockMark();
}
