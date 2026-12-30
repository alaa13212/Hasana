using System.Buffers.Text;
using System.Text.RegularExpressions;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for web addresses written as text.</summary>
public static class WebAddressExtensions
{
    private const string SENTENCE_MARKS = ".,;:!?'*_~…";
    private const string OPENING_BRACKETS = "([{";
    private const string CLOSING_BRACKETS = ")]}";

    private static readonly string[] PICTURE_DATA = ["data:image/png;base64,", "data:image/jpeg;base64,", "data:image/gif;base64,", "data:image/webp;base64,"];

    private static readonly Regex WEB_ADDRESS = new(@"(?<![A-Za-z0-9])(?:https?://|www\.)[\p{L}\p{N}\[][^\s<>""«»“”،؛؟]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex WITHOUT_SCHEME = new(@"^[^\s/?#@:\\]+\.[^\s/?#@:\\]+(?::\d+)?(?:[/?#]\S*)?$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Whether <paramref name="text" />, trimmed, is a whole http or https address.</summary>
    public static bool IsWebAddress(this string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);

    /// <summary>
    ///     The web address a person means by <paramref name="text" />, trimmed: a whole http or https address as it is, and one that starts with a
    ///     host with a dot over https; null when it is neither.
    /// </summary>
    public static string? AsWebAddress(this string? text)
    {
        string address = text?.Trim() ?? string.Empty;
        if (address.IsWebAddress())
            return address;

        string completed = $"https://{address}";
        return WITHOUT_SCHEME.IsMatch(address) && completed.IsWebAddress() ? completed : null;
    }

    /// <summary>The whole https address <paramref name="text" /> is; null when it is none.</summary>
    public static Uri? AsHttpsAddress(this string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out Uri? address) && address.Scheme == Uri.UriSchemeHttps ? address : null;

    /// <summary>
    ///     The scheme, host and port of <paramref name="text" />, trimmed, without a slash at the end; null when it is no http or https address or
    ///     has a path, query, fragment or user info.
    /// </summary>
    public static string? AsServerAddress(this string text)
    {
        if (!text.IsWebAddress())
            return null;

        Uri address = new(text.Trim());
        string server = address.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
        return address.AbsoluteUri == server + "/" ? server : null;
    }

    /// <summary>Whether <paramref name="text" /> is the address of data that holds a whole PNG, JPEG, GIF or WebP picture.</summary>
    public static bool IsPictureData(this string text) =>
        Array.Find(PICTURE_DATA, opening => text.StartsWith(opening, StringComparison.OrdinalIgnoreCase)) is { } start && Base64.IsValid(text.AsSpan(start.Length), out int length) && length > 0;

    /// <summary>Where the web addresses in <paramref name="text" /> stand, in order, each with the marks written right after it.</summary>
    public static IReadOnlyList<Range> WebAddresses(this string text) =>
        WEB_ADDRESS.Matches(text).Select(match => match.Index..(match.Index + match.Length)).ToList();

    /// <summary>
    ///     The length of <paramref name="address" /> without the marks at its end that belong to the sentence, or close a bracket opened before it. Its
    ///     first <paramref name="kept" /> characters always count.
    /// </summary>
    public static int LengthWithoutEndMarks(this string address, int kept)
    {
        int[] unopened = CLOSING_BRACKETS.Zip(OPENING_BRACKETS, (closing, opening) => address.Count(letter => letter == closing) - address.Count(letter => letter == opening)).ToArray();
        int length = address.Length;
        while (length > kept)
        {
            char last = address[length - 1];
            int bracket = CLOSING_BRACKETS.IndexOf(last);
            if (bracket >= 0 ? unopened[bracket]-- <= 0 : !SENTENCE_MARKS.Contains(last))
                break;

            length--;
        }

        return length;
    }
}
