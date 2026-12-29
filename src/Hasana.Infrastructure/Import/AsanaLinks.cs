using System.Text.RegularExpressions;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The links to Asana's items of one kind in imported text, as <see cref="AsanaText" /> stores them, with Markdown's special characters escaped.</summary>
/// <param name="kind">What such an item is in Hasana.</param>
/// <param name="links">Reads one link, its item's Asana id in the group <c>gid</c>.</param>
internal sealed class AsanaLinks(MentionKind kind, Regex links)
{
    /// <summary>What an imported text holds when it may hold a link to an item of Asana: the start of every such link after its scheme.</summary>
    public const string LINK_MARK = "app.asana.com/";

    /// <summary>
    ///     The pattern of a link's query, if any, taking each escaped <c>_</c>, <c>*</c>, <c>#</c>, <c>~</c> or <c>|</c> whole and ending before the Markdown and the punctuation, Latin or Arabic,
    ///     after it.
    /// </summary>
    public const string QUERY = @"(?:\?(?:[^\s()\[\]*\\~<>]|\\[_*#~|])*(?<![.,;:!?'""\u060C\u061B\u061F]))?";

    /// <summary>
    ///     The pattern of what stands before an address of Asana: nothing, or, in the group <see cref="LINK_GROUP" />, the start of the link the address is of, with the words it shows, if any,
    ///     in the group <see cref="WORDS_GROUP" />. An address that ends otherwise than <see cref="LINK_END" /> reads stays the link it is.
    /// </summary>
    public const string LINK_START = @"(?:(?<=(?<!\\)(?:\\\\)*)(?<" + LINK_GROUP + @">\[(?<" + WORDS_GROUP + @">(?:\\.|[^\[\]\\])*)\]\(|<)|(?<!(?<!\\)(?:\\\\)*(?:\]\(|<)))";

    /// <summary>The pattern of what ends the link that <see cref="LINK_START" /> starts.</summary>
    public const string LINK_END = "(?(" + LINK_GROUP + ")[)>])";

    /// <summary>The group of the start of the link an address is of.</summary>
    public const string LINK_GROUP = "link";

    /// <summary>The group of the words a link shows.</summary>
    private const string WORDS_GROUP = "words";

    private const string GID_GROUP = "gid";

    /// <summary>The Asana ids of the items <paramref name="text" /> links to, each once, in the order first linked.</summary>
    public IReadOnlyList<string> GidsIn(string text) => text.MatchesOutsideCode(links).Select(link => link.Groups[GID_GROUP].Value).Distinct().ToList();

    /// <summary>
    ///     <paramref name="text" /> with each link to an item among <paramref name="ids" />, by Asana id, written as a Mention of what it is in Hasana, after the words the link
    ///     shows, if any.
    /// </summary>
    public string ToMentions(string text, IReadOnlyDictionary<string, long> ids) =>
        text.ReplaceOutsideCode(links, link => ids.TryGetValue(link.Groups[GID_GROUP].Value, out long id) ? BesideWordsOf(link, new MentionLink(kind, id).ToMarkdown()) : link.Value).KeepExclamationMarks();

    /// <summary><paramref name="mention" /> after the words that <paramref name="link" />, read with <see cref="LINK_START" />, shows; alone when it shows none.</summary>
    public static string BesideWordsOf(Match link, string mention) => link.Groups[WORDS_GROUP].Success ? $"{link.Groups[WORDS_GROUP].Value} ({mention})" : mention;
}
