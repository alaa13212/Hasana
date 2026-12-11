using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the mentions a text holds.</summary>
internal static class MentionExtensions
{
    /// <summary>The mention of a Hasana link that names a person, task, team, project or portfolio.</summary>
    public static Mention ToMention(this MentionLink link) => new() { Kind = link.Kind, TargetId = link.Id };
}
