using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Domain.Activity;

namespace Hasana.Server.Client.Components;

/// <summary>One line of a task's feed: a comment, or a change from its activity history.</summary>
public sealed record FeedEntry(DateTimeOffset At, CommentView? Comment, ActivityView? Change)
{
    /// <summary>Whether the entry stays in the feed when it shows comments: every comment, and the changes that say where the task stands.</summary>
    public bool IsMain => Change is null || Change.Kind is ActivityKind.Created or ActivityKind.Assigned or ActivityKind.AssignedToTeam or ActivityKind.Forwarded or ActivityKind.HandedOff or ActivityKind.ReturnedToIntake or ActivityKind.Declined or ActivityKind.MergedInto or ActivityKind.ReviewCancelled or ActivityKind.StatusChanged;

    public static FeedEntry Of(CommentView comment) => new(comment.CreatedAt, comment, null);

    public static FeedEntry Of(ActivityView change) => new(change.At, null, change);
}
