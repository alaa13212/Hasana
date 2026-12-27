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
    public const string QUERY = @"(?:\?(?:[^\s()\[\]*\\]|\\[_*#~|])*(?<![.,;:!?'""\u060C\u061B\u061F]))?";

    private const string GID_GROUP = "gid";

    /// <summary>The Asana ids of the items <paramref name="text" /> links to, each once, in the order first linked.</summary>
    public IReadOnlyList<string> GidsIn(string text) => links.Matches(text).Select(link => link.Groups[GID_GROUP].Value).Distinct().ToList();

    /// <summary><paramref name="text" /> with each link to an item among <paramref name="ids" />, by Asana id, written as a Mention of what it is in Hasana.</summary>
    public string ToMentions(string text, IReadOnlyDictionary<string, long> ids) =>
        links.Replace(text, link => ids.TryGetValue(link.Groups[GID_GROUP].Value, out long id) ? new MentionLink(kind, id).ToMarkdown() : link.Value).KeepExclamationMarks();
}
