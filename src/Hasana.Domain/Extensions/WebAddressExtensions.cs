using System.Text.RegularExpressions;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for web addresses written as text.</summary>
public static class WebAddressExtensions
{
    private const string SENTENCE_MARKS = ".,;:!?'*_~…،؛؟";

    private static readonly Regex WEB_ADDRESS = new(@"(?<![A-Za-z0-9])(?:https?://|www\.)[\p{L}\p{N}\[][^\s<>""«»“”]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Whether <paramref name="text" />, trimmed, is a whole http or https address.</summary>
    public static bool IsWebAddress(this string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);

    /// <summary>Where the web addresses in <paramref name="text" /> stand, in order, without the marks that end the sentence or the brackets around them.</summary>
    public static IReadOnlyList<Range> WebAddresses(this string text) =>
        WEB_ADDRESS.Matches(text).Select(match => match.Index..(match.Index + LengthWithoutMarks(match.Value))).ToList();

    private static int LengthWithoutMarks(string address)
    {
        int length = address.Length;
        while (length > 0 && (SENTENCE_MARKS.Contains(address[length - 1]) || IsUnopenedBracket(address[..length])))
            length--;

        return length;
    }

    private static bool IsUnopenedBracket(string address) => address[^1] switch
    {
        ')' => address.Count(letter => letter == ')') > address.Count(letter => letter == '('),
        ']' => address.Count(letter => letter == ']') > address.Count(letter => letter == '['),
        _ => false,
    };
}
