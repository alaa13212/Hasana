using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Reviews;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>One line of a task's feed: a comment, a change from its activity history, or a step of a review.</summary>
public sealed record FeedEntry(DateTimeOffset At, CommentView? Comment, ActivityView? Change, ReviewStep? Step = null, DecisionStep? Decision = null)
{
    /// <summary>Whether the entry stays in the feed when it shows comments: every comment, every step of a review, and the changes that say where the task stands and that no step says already.</summary>
    public bool IsMain => Change is null || IsMoveByHand || Change.Kind is ActivityKind.Created or ActivityKind.CreatedByRepeat or ActivityKind.CreatedThroughForm or ActivityKind.FormFilledIn or ActivityKind.Assigned or ActivityKind.AssignedToTeam or ActivityKind.Forwarded or ActivityKind.HandedOff or ActivityKind.ReturnedToIntake or ActivityKind.ReturnedOnApproval or ActivityKind.ReturnedOnApprovalToIntake or ActivityKind.Declined or ActivityKind.TaskDeleted or ActivityKind.TaskRestored or ActivityKind.MergedInto or ActivityKind.ReviewCancelled or ActivityKind.DecisionWithdrawn;

    /// <summary>Whether the entry is part of a review's back-and-forth.</summary>
    public bool IsOfReview => Step is not null || Decision is not null
                              || Change?.Kind is ActivityKind.ReviewChanged or ActivityKind.ReviewCancelled
                                  or ActivityKind.ReviewRouted or ActivityKind.DecisionRouted
                                  or ActivityKind.ReviewHanded or ActivityKind.ReviewDeclined
                                  or ActivityKind.DecisionChanged or ActivityKind.DecisionWithdrawn
                                  or ActivityKind.ReviewAttachmentAdded or ActivityKind.ReviewAttachmentRemoved or ActivityKind.ReviewAttachmentRestored;

    /// <summary>Whether the entry is a change to a status that no review or decision gives.</summary>
    private bool IsMoveByHand => Change is { Kind: ActivityKind.StatusChanged, To: { } to } && !Enum.Parse<WorkStatus>(to).IsOnReviewPath();

    /// <summary>Whether the person with <paramref name="personId" /> made the entry themselves, not through an agent.</summary>
    public bool IsBy(long? personId) => personId is not null && personId == this switch
    {
        { Comment.Author: { Kind: ActorKind.Person } author } => author.Id,
        { Change.Actor: { Kind: ActorKind.Person } actor } => actor.Id,
        { Step: { GitHubReview: null } step } => (step.Verdict?.Reviewer ?? step.Round.Author).Id,
        { Decision: { } decision } => (decision.IsAnswer ? decision.Round.Decider! : decision.Round.Author).Id,
        _ => null,
    };

    public static FeedEntry Of(CommentView comment) => new(comment.CreatedAt, comment, null);

    public static FeedEntry Of(ActivityView change) => new(change.At, null, change);

    /// <summary>Every round submitted and every verdict given on the review's deliverables.</summary>
    public static IEnumerable<FeedEntry> Of(WorkReviewView review) =>
        review.Deliverables.SelectMany(deliverable => deliverable.Rounds.SelectMany(round => round.Verdicts
            .Select(verdict => new FeedEntry(verdict.At, null, null, new ReviewStep(deliverable.Name, round, verdict, deliverable.Verdicts, IsNumbered: deliverable.Rounds.Count > 1)))
            .Concat((round.GitHubReviews ?? [])
                .Select(reviewed => new FeedEntry(reviewed.At, null, null, new ReviewStep(deliverable.Name, round, GitHubReview: reviewed, IsNumbered: deliverable.Rounds.Count > 1))))
            .Prepend(new FeedEntry(round.SubmittedAt, null, null, new ReviewStep(deliverable.Name, round, IsNumbered: deliverable.Rounds.Count > 1)))));

    /// <summary>Every round asked and every answer given on the Decision requests.</summary>
    public static IEnumerable<FeedEntry> Of(IEnumerable<DecisionRequestView> decisions) =>
        decisions.SelectMany(decision => decision.Rounds.SelectMany(round =>
        {
            bool isNumbered = decision.Rounds.Count > 1;
            FeedEntry asked = new(round.AskedAt, null, null, null, new DecisionStep(round, false, isNumbered));
            return round.DecidedAt is { } decidedAt ? [asked, new FeedEntry(decidedAt, null, null, null, new DecisionStep(round, true, isNumbered))] : new[] { asked };
        }));
}
