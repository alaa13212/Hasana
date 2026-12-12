using System.Globalization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for text a person writes.</summary>
public static class TextExtensions
{
    private const int INITIALS_SHOWN = 2;

    /// <summary>Keeps two Arabic initials from joining into one word.</summary>
    private const char NON_JOINER = '\u200C';

    private static readonly char[] LINK_TEXT_SPECIALS = ['\\', '[', ']'];

    /// <summary><paramref name="text" /> with the characters that would end a Markdown link's text escaped.</summary>
    public static string EscapeMarkdownLinkText(this string text) =>
        text.IndexOfAny(LINK_TEXT_SPECIALS) < 0 ? text : string.Concat(text.Select(character => LINK_TEXT_SPECIALS.Contains(character) ? $"\\{character}" : character.ToString()));

    /// <summary><paramref name="text" /> followed by <paramref name="word" /> and a space, with a space between them unless the text is empty or already ends in one.</summary>
    public static string AppendWord(this string text, string word) =>
        text.Length == 0 || char.IsWhiteSpace(text[^1]) ? $"{text}{word} " : $"{text} {word} ";

    /// <summary>The first letters of the first two words of <paramref name="name" />, as an avatar shows them.</summary>
    public static string Initials(this string name) =>
        string.Join(NON_JOINER, name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(INITIALS_SHOWN).Select(word => StringInfo.GetNextTextElement(word).ToUpperInvariant()));
}
