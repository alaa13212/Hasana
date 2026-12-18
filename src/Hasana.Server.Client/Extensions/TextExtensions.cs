using System.Globalization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for text a person writes.</summary>
public static class TextExtensions
{
    private const int INITIALS_SHOWN = 2;

    /// <summary>Keeps two Arabic initials from joining into one word.</summary>
    private const char NON_JOINER = '\u200C';


    /// <summary><paramref name="text" /> followed by <paramref name="word" /> and a space, with a space between them unless the text is empty or already ends in one.</summary>
    public static string AppendWord(this string text, string word) =>
        text.Length == 0 || char.IsWhiteSpace(text[^1]) ? $"{text}{word} " : $"{text} {word} ";

    /// <summary>The first letters of the first two words of <paramref name="name" />, as an avatar shows them.</summary>
    public static string Initials(this string name) =>
        string.Join(NON_JOINER, name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(INITIALS_SHOWN).Select(word => StringInfo.GetNextTextElement(word).ToUpperInvariant()));
}
