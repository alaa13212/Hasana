using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the mentions a text holds.</summary>
internal static class MentionExtensions
{
    /// <summary>The mention of a Hasana link that names a person, task, team, project or portfolio.</summary>
    public static Mention ToMention(this MentionLink link) => new() { Kind = link.Kind, TargetId = link.Id };

    /// <summary>The Mention of <paramref name="link" />, as it is stored.</summary>
    public static string ToMarkdown(this MentionLink link) => $"[]({link.ToAddress()})";

    /// <summary>The ids of what the mentions of <paramref name="kind" /> name, each once, in the order first named.</summary>
    public static long[] IdsOf(this IEnumerable<MentionLink> mentions, MentionKind kind) => mentions.Where(mention => mention.Kind == kind).Select(mention => mention.Id).Distinct().ToArray();
}
