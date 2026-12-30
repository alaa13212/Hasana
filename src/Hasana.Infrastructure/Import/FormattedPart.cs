using System.Text;
using Hasana.Domain.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A character of a line of Markdown, escaped where it needs to be, or a whole link, address or stretch of code, with how it is emphasised.</summary>
/// <param name="First">The character that Markdown reads first in it.</param>
/// <param name="Last">The character that Markdown reads last in it.</param>
internal readonly record struct FormattedPart(string Markdown, Emphasis Emphasis, Rune First, Rune Last)
{
    private const char CODE_MARK = '`';

    private static readonly Rune OPENING = new('[');

    private static readonly Rune CLOSING = new(')');

    /// <summary>The words of a stretch of code; null for anything else.</summary>
    public string? Code { get; init; }

    public bool IsBlank => Rune.IsWhiteSpace(First) && Code is null;

    /// <summary>Whether it starts with punctuation or a symbol.</summary>
    public bool HasMarkFirst => IsMark(First);

    /// <summary>Whether it ends with punctuation or a symbol.</summary>
    public bool HasMarkLast => IsMark(Last);

    /// <summary>The link, or the address that may become one, that <paramref name="markdown" /> is.</summary>
    public static FormattedPart OfLink(string markdown, Emphasis emphasis) => new(markdown, emphasis, OPENING, CLOSING);

    /// <summary>The <paramref name="words" />, on one line, as a stretch of code.</summary>
    public static FormattedPart OfCode(string words, Emphasis emphasis)
    {
        string fence = new(CODE_MARK, words.LongestRunOf(CODE_MARK) + 1);
        bool isPadded = words[0] == CODE_MARK || words[^1] == CODE_MARK || (words[0] == ' ' && words[^1] == ' ' && !string.IsNullOrWhiteSpace(words));
        string padding = isPadded ? " " : string.Empty;
        Rune mark = new(CODE_MARK);
        return new FormattedPart(fence + padding + words + padding + fence, emphasis, mark, mark) { Code = words };
    }

    private static bool IsMark(Rune character) => Rune.IsPunctuation(character) || Rune.IsSymbol(character);
}
