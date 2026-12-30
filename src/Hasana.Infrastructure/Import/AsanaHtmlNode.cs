using System.Net;
using System.Text.RegularExpressions;

namespace Hasana.Infrastructure.Import;

/// <summary>A tag of the rich text Asana keeps with what stands in it, or a stretch of its words, which has no tag.</summary>
internal sealed partial class AsanaHtmlNode
{
    /// <summary>How many tags may stand open inside each other; one past them holds nothing, and what it held stands beside it.</summary>
    private const int MAX_DEPTH = 50;

    private const string ADDRESS_ATTRIBUTE = "href";

    private const string GID_ATTRIBUTE = "data-asana-gid";

    private const string TYPE_ATTRIBUTE = "data-asana-type";

    private const string NAMED_ATTRIBUTE = "data-asana-dynamic";

    /// <summary>The tags that never hold anything.</summary>
    private static readonly HashSet<string> EMPTY = ["img", "br", "hr"];

    private readonly List<AsanaHtmlNode> _children = new();

    private readonly string _words;

    /// <summary>The tag in lower case; empty for words.</summary>
    public string Tag { get; }

    public IReadOnlyDictionary<string, string> Attributes { get; }

    public IReadOnlyList<AsanaHtmlNode> Children => _children;

    /// <summary>All words in it, as they were typed.</summary>
    public string Words => _children.Count == 0 ? _words : string.Concat(_children.Select(child => child.Words));

    /// <summary>The address it links to; null for none.</summary>
    public string? Address => Attributes.GetValueOrDefault(ADDRESS_ATTRIBUTE)?.Trim() is { Length: > 0 } address ? address : null;

    /// <summary>The Asana id of the user, task, project or file it stands for; null for none.</summary>
    public string? Gid => Attributes.GetValueOrDefault(GID_ATTRIBUTE);

    /// <summary>Whether it stands for an item of Asana under the name of that item rather than under words of the writer.</summary>
    public bool IsNamedByAsana => Attributes.ContainsKey(TYPE_ATTRIBUTE) && Attributes.GetValueOrDefault(NAMED_ATTRIBUTE) != "false";

    /// <summary>The Asana user it mentions; null when it mentions none.</summary>
    public AsanaPerson? Mentioned => Address is not null && Gid is { } gid && Attributes.GetValueOrDefault(TYPE_ATTRIBUTE) == AsanaPerson.USER_TYPE ? new AsanaPerson(gid, Words.Trim().TrimStart('@')) : null;

    private AsanaHtmlNode(string tag, string words, IReadOnlyDictionary<string, string> attributes) => (Tag, _words, Attributes) = (tag, words, attributes);

    /// <summary>What stands at the top of <paramref name="html" />, in order; nothing for no text. A tag never closed ends with the one around it.</summary>
    public static IReadOnlyList<AsanaHtmlNode> ListOf(string? html)
    {
        AsanaHtmlNode top = new(string.Empty, string.Empty, new Dictionary<string, string>());
        List<AsanaHtmlNode> open = [top];
        foreach (Match token in Tokens().Matches(html ?? string.Empty))
        {
            if (!token.Groups["tag"].Success)
            {
                open[^1]._children.Add(new AsanaHtmlNode(string.Empty, WebUtility.HtmlDecode(token.Value).ReplaceLineEndings("\n"), top.Attributes));
                continue;
            }

            string tag = token.Groups["tag"].Value.ToLowerInvariant();
            if (token.Groups["end"].Success)
            {
                int opened = open.FindLastIndex(node => node.Tag == tag);
                if (opened > 0)
                    open.RemoveRange(opened, open.Count - opened);

                continue;
            }

            AsanaHtmlNode added = new(tag, string.Empty, AttributesIn(token.Groups["attributes"].Value));
            open[^1]._children.Add(added);
            if (!token.Groups["empty"].Success && !EMPTY.Contains(tag) && open.Count <= MAX_DEPTH)
                open.Add(added);
        }

        return top.Children;
    }

    /// <summary>Itself and everything in it, in the order of the text.</summary>
    public IEnumerable<AsanaHtmlNode> WithDescendants() => _children.SelectMany(child => child.WithDescendants()).Prepend(this);

    private static Dictionary<string, string> AttributesIn(string text) => Attribute().Matches(text).DistinctBy(attribute => attribute.Groups["name"].Value.ToLowerInvariant())
        .ToDictionary(attribute => attribute.Groups["name"].Value.ToLowerInvariant(), attribute => WebUtility.HtmlDecode(attribute.Groups["value"].Value));

    /// <summary>A tag, or words up to the next one.</summary>
    [GeneratedRegex(@"<(?:(?<end>/)(?<tag>[a-zA-Z][a-zA-Z0-9]*)[^<>]*|(?<tag>[a-zA-Z][a-zA-Z0-9]*)(?<attributes>(?>[^<>""']+?(?=[<>""']|/>)|""[^""]*""|'[^']*')*)(?<empty>/)?)>|<|[^<]+")]
    private static partial Regex Tokens();

    [GeneratedRegex(@"(?<name>[a-zA-Z][a-zA-Z0-9-]*)\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)')")]
    private static partial Regex Attribute();
}
