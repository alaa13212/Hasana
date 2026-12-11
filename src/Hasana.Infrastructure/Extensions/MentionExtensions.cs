using Hasana.Domain.Comments;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the mentions a text holds.</summary>
internal static class MentionExtensions
{
    /// <summary>The mention of a Hasana link that names a person, task, team, project or portfolio.</summary>
    public static Mention ToMention(this HasanaLink link) => new() { Kind = link.Kind.ToMentionKind(), TargetId = link.Id };

    private static MentionKind ToMentionKind(this HasanaLinkKind kind) => kind switch
    {
        HasanaLinkKind.Person => MentionKind.Person,
        HasanaLinkKind.Task => MentionKind.Task,
        HasanaLinkKind.Team => MentionKind.Team,
        HasanaLinkKind.Project => MentionKind.Project,
        HasanaLinkKind.Portfolio => MentionKind.Portfolio,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of link names nothing a comment mentions."),
    };
}
