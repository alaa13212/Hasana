using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;

namespace Hasana.Server.Client.Extensions;

/// <summary>Helpers for text a person writes.</summary>
public static class TextExtensions
{
    private const int INITIALS_SHOWN = 2;

    private const char ELLIPSIS = '\u2026';

    /// <summary>Keeps two Arabic initials from joining into one word.</summary>
    private const char NON_JOINER = '\u200C';

    private const string MAIL_SCHEME = "mailto:";

    /// <summary>What a web address has before its path, and a mail address nowhere.</summary>
    private const char PATH_START = '/';

    /// <summary>What stands between the mail addresses of one link.</summary>
    private const char RECIPIENT_END = ',';

    /// <summary>What stands after the mail addresses of a link, before a subject and the like.</summary>
    private const char QUERY_START = '?';

    /// <summary><paramref name="text" />, cut to end with an ellipsis when it is longer than <paramref name="length" /> characters.</summary>
    public static string CutTo(this string text, int length)
    {
        if (text.Length <= length)
            return text;

        int end = length - 1;
        return (char.IsHighSurrogate(text[end - 1]) ? text[..(end - 1)] : text[..end]).TrimEnd() + ELLIPSIS;
    }

    /// <summary>
    ///     The address a link typed as <paramref name="text" /> opens: a mail address, or a web address as
    ///     <see cref="WebAddressExtensions.AsWebAddress" /> reads it; empty for no text, and null when it is neither.
    /// </summary>
    public static string? ToLinkAddress(this string text)
    {
        string address = text.Trim();
        if (address.Length == 0)
            return address;

        if (address.StartsWith(MAIL_SCHEME, StringComparison.OrdinalIgnoreCase))
            return address[MAIL_SCHEME.Length..].Split(QUERY_START)[0].Split(RECIPIENT_END).All(recipient => EmailAddress.IsValid(Uri.UnescapeDataString(recipient))) ? address : null;

        return !address.Contains(PATH_START) && EmailAddress.IsValid(address) ? MAIL_SCHEME + address : address.AsWebAddress();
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
