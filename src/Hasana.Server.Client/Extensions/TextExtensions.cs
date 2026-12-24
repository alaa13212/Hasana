using System.Globalization;
using Hasana.Domain.Comments;
using Hasana.Domain.People;

namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for text a person writes.</summary>
public static class TextExtensions
{
    private const int INITIALS_SHOWN = 2;

    private const char ELLIPSIS = '\u2026';

    /// <summary>Keeps two Arabic initials from joining into one word.</summary>
    private const char NON_JOINER = '\u200C';

    /// <summary>What a web address has before its path, and a mail address nowhere.</summary>
    private const char PATH_START = '/';

    /// <summary><paramref name="text" /> followed by <paramref name="word" /> and a space, with a space between them unless the text is empty or already ends in one.</summary>
    public static string AppendWord(this string text, string word) =>
        text.Length == 0 || char.IsWhiteSpace(text[^1]) ? $"{text}{word} " : $"{text} {word} ";

    /// <summary><paramref name="text" />, cut to end with an ellipsis when it is longer than <paramref name="length" /> characters.</summary>
    public static string CutTo(this string text, int length)
    {
        if (text.Length <= length)
            return text;

        int end = length - 1;
        return (char.IsHighSurrogate(text[end - 1]) ? text[..(end - 1)] : text[..end]).TrimEnd() + ELLIPSIS;
    }

    /// <summary>
    ///     The address a link typed as <paramref name="text" /> opens: as typed when it starts with a scheme links open, a mail address when it
    ///     is one, and a site read over https otherwise; empty for no text.
    /// </summary>
    public static string ToLinkAddress(this string text)
    {
        string address = text.Trim();
        if (address.Length == 0 || LinkAddress.HasOpenedScheme(address))
            return address;

        return !address.Contains(PATH_START) && EmailAddress.IsValid(address) ? $"mailto:{address}" : $"https://{address}";
    }

    /// <summary>Whether <paramref name="words" /> stand anywhere in <paramref name="text" />, in any case and with or without marks over letters.</summary>
    public static bool HoldsWords(this string? text, string words) =>
        text is not null && CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, words, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Whether <paramref name="text" /> starts with <paramref name="words" />, matched as <see cref="HoldsWords" /> does.</summary>
    public static bool StartsWithWords(this string text, string words) =>
        CultureInfo.CurrentCulture.CompareInfo.IsPrefix(text, words, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    /// <summary>The first letters of the first two words of <paramref name="name" />, as an avatar shows them.</summary>
    public static string Initials(this string name) =>
        string.Join(NON_JOINER, name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(INITIALS_SHOWN).Select(word => StringInfo.GetNextTextElement(word).ToUpperInvariant()));
}
