using System.Net;
using System.Text.RegularExpressions;

namespace Hasana.Infrastructure.Import;

/// <summary>A piece of the rich text Asana keeps: words, or a link with its words, its address and the Asana user it mentions, null for any other link.</summary>
internal readonly partial record struct AsanaHtmlPiece(string Words, string? Address, AsanaPerson? Mentioned)
{
    private const string USER = "user";

    private const string ADDRESS_ATTRIBUTE = "href";

    private const string GID_ATTRIBUTE = "data-asana-gid";

    private const string TYPE_ATTRIBUTE = "data-asana-type";

    /// <summary>The pieces of <paramref name="html" />, in order; none for no text.</summary>
    public static IReadOnlyList<AsanaHtmlPiece> ListOf(string? html) => Pieces().Matches(html ?? string.Empty).Where(piece => !piece.Groups["tag"].Success).Select(Of).ToList();

    private static AsanaHtmlPiece Of(Match piece)
    {
        if (piece.Groups["text"].Success)
            return new AsanaHtmlPiece(WebUtility.HtmlDecode(piece.Value), null, null);

        Dictionary<string, string> attributes = Attributes().Matches(piece.Groups["attributes"].Value).DistinctBy(attribute => attribute.Groups["name"].Value)
            .ToDictionary(attribute => attribute.Groups["name"].Value, attribute => WebUtility.HtmlDecode(attribute.Groups["value"].Value));
        string words = WebUtility.HtmlDecode(Tags().Replace(piece.Groups["words"].Value, string.Empty));
        string? address = attributes.GetValueOrDefault(ADDRESS_ATTRIBUTE);
        bool isMention = !string.IsNullOrEmpty(address) && attributes.GetValueOrDefault(TYPE_ATTRIBUTE) == USER;
        return new AsanaHtmlPiece(words, address, isMention && attributes.TryGetValue(GID_ATTRIBUTE, out string? gid) ? new AsanaPerson(gid, words.Trim().TrimStart('@')) : null);
    }

    [GeneratedRegex(@"<a\s(?<attributes>[^>]*)(?<!/)>(?<words>.*?)</a>|(?<tag><[^>]*>?)|(?<text>[^<]+)", RegexOptions.Singleline)]
    private static partial Regex Pieces();

    [GeneratedRegex(@"(?<!\S)(?<name>[a-z-]+)=""(?<value>[^""]*)""")]
    private static partial Regex Attributes();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();
}
