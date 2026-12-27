using System.Text.RegularExpressions;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The links to Asana's items of one kind in imported text, as <see cref="AsanaText" /> stores them, with Markdown's special characters escaped.</summary>
/// <param name="kind">What such an item is in Hasana.</param>
/// <param name="links">Reads one link, its item's Asana id in the group <c>gid</c>.</param>
internal sealed class AsanaLinks(MentionKind kind, Regex links)
{
    private const string GID_GROUP = "gid";

    /// <summary>The Asana ids of the items <paramref name="text" /> links to, each once, in the order first linked.</summary>
    public IReadOnlyList<string> GidsIn(string text) => links.Matches(text).Select(link => link.Groups[GID_GROUP].Value).Distinct().ToList();

    /// <summary><paramref name="text" /> with each link to an item among <paramref name="ids" />, by Asana id, written as a Mention of what it is in Hasana.</summary>
    public string ToMentions(string text, IReadOnlyDictionary<string, long> ids) =>
        links.Replace(text, link => ids.TryGetValue(link.Groups[GID_GROUP].Value, out long id) ? new MentionLink(kind, id).ToMarkdown() : link.Value).KeepExclamationMarks();
}
