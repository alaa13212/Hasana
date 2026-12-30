using System.Text.Json.Nodes;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>An Asana user, or an Asana team a portfolio or goal is shared with, as a record of the crawl names them: their id and the name beside it, which may be missing.</summary>
internal readonly record struct AsanaPerson(string Gid, string? Name)
{
    /// <summary>The type Asana names for a user.</summary>
    public const string USER_TYPE = "user";

    /// <summary>The user or team that <paramref name="record" /> names; null when it names none.</summary>
    public static AsanaPerson? Of(JsonNode? record) => record.GidOf() is { } gid ? new AsanaPerson(gid, record!["name"].AsText()) : null;

    /// <summary>The user that <paramref name="record" />, an owner, member or follower, names, one without a type counting as a user; null when it names none, or an Asana AI teammate.</summary>
    public static AsanaPerson? OfUser(JsonNode? record) => record?["resource_type"].AsText() is null or USER_TYPE ? Of(record) : null;

    /// <summary>A Mention, in Markdown, of who the user is among <paramref name="people" />, by Asana id, or an @ and their name when they are none of these.</summary>
    public string ToMarkdown(IReadOnlyDictionary<string, long> people) =>
        people.TryGetValue(Gid, out long id) ? new MentionLink(MentionKind.Person, id).ToMarkdown() : $"@{Name.AsPlainName()}".ToMarkdownLine();
}
