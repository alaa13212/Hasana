using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Reviews;
using Hasana.Domain.Activity;

namespace Hasana.Server.Client.Components;

/// <summary>One line of a task's feed: a comment, a change from its activity history, or a step of a review.</summary>
public sealed record FeedEntry(DateTimeOffset At, CommentView? Comment, ActivityView? Change, ReviewStep? Step = null, DecisionStep? Decision = null)
{
    /// <summary>Whether the entry stays in the feed when it shows comments: every comment, every step of a review, and the changes that say where the task stands.</summary>
    public bool IsMain => Change is null || Change.Kind is ActivityKind.Created or ActivityKind.CreatedByRepeat or ActivityKind.Assigned or ActivityKind.AssignedToTeam or ActivityKind.Forwarded or ActivityKind.HandedOff or ActivityKind.ReturnedToIntake or ActivityKind.ReturnedOnApproval or ActivityKind.ReturnedOnApprovalToIntake or ActivityKind.Declined or ActivityKind.TaskDeleted or ActivityKind.TaskRestored or ActivityKind.MergedInto or ActivityKind.ReviewCancelled or ActivityKind.DecisionWithdrawn or ActivityKind.StatusChanged;

    /// <summary>Whether the entry is part of a review's back-and-forth.</summary>
    public bool IsOfReview => Step is not null || Decision is not null
                              || Change?.Kind is ActivityKind.ReviewChanged or ActivityKind.ReviewCancelled
                                  or ActivityKind.ReviewRouted or ActivityKind.DecisionRouted
                                  or ActivityKind.ReviewHanded or ActivityKind.ReviewDeclined
                                  or ActivityKind.DecisionChanged or ActivityKind.DecisionWithdrawn
                                  or ActivityKind.ReviewAttachmentAdded or ActivityKind.ReviewAttachmentRemoved or ActivityKind.ReviewAttachmentRestored;

    public static FeedEntry Of(CommentView comment) => new(comment.CreatedAt, comment, null);

    public static FeedEntry Of(ActivityView change) => new(change.At, null, change);

    /// <summary>Every round submitted and every verdict given on the review's deliverables.</summary>
    public static IEnumerable<FeedEntry> Of(WorkReviewView review) =>
        review.Deliverables.SelectMany(deliverable => deliverable.Rounds.SelectMany(round => round.Verdicts
            .Select(verdict => new FeedEntry(verdict.At, null, null, new ReviewStep(deliverable.Name, round, verdict, deliverable.Verdicts)))
            .Concat((round.GitHubReviews ?? [])
                .Select(reviewed => new FeedEntry(reviewed.At, null, null, new ReviewStep(deliverable.Name, round, GitHubReview: reviewed))))
            .Prepend(new FeedEntry(round.SubmittedAt, null, null, new ReviewStep(deliverable.Name, round)))));

    /// <summary>Every round asked and every answer given on the Decision requests.</summary>
    public static IEnumerable<FeedEntry> Of(IEnumerable<DecisionRequestView> decisions) =>
        decisions.SelectMany(decision => decision.Rounds).SelectMany(round =>
        {
            FeedEntry asked = new(round.AskedAt, null, null, null, new DecisionStep(round));
            return round.DecidedAt is { } decidedAt ? [asked, new FeedEntry(decidedAt, null, null, null, new DecisionStep(round, true))] : new[] { asked };
        });
}
