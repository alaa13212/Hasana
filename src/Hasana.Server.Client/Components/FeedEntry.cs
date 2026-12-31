using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Reviews;
using Hasana.Domain.People;

namespace Hasana.Server.Client.Components;

/// <summary>One line of a task's feed: a comment, a change from its activity history, or a step of a review.</summary>
public sealed record FeedEntry(DateTimeOffset At, CommentView? Comment, ActivityView? Change, ReviewStep? Step = null, DecisionStep? Decision = null)
{
    /// <summary>Whether the entry is a step of a review or a Decision request.</summary>
    public bool IsStep => Step is not null || Decision is not null;

    /// <summary>Whether the person with <paramref name="personId" /> made the entry themselves, not through an agent.</summary>
    public bool IsBy(long? personId) => personId is not null && personId == this switch
    {
        { Comment.Author: { Kind: ActorKind.Person } author } => author.Id,
        { Change.Actor: { Kind: ActorKind.Person } actor } => actor.Id,
        { Step.Verdict: { } verdict } => verdict.Reviewer.Id,
        { Step: { GitHubReview: null, Round: { IsByAgent: false } round } } => round.Author.Id,
        { Decision: { } decision } => (decision.IsAnswer ? decision.Round.Decider! : decision.Round.Author).Id,
        _ => null,
    };

    public static FeedEntry Of(CommentView comment) => new(comment.CreatedAt, comment, null);

    public static FeedEntry Of(ActivityView change) => new(change.At, null, change);

    /// <summary>Every round submitted and every verdict given on the review's deliverables, each called what <paramref name="headingOf" /> gives, empty for nothing.</summary>
    public static IEnumerable<FeedEntry> Of(WorkReviewView review, Func<DeliverableView, string> headingOf) =>
        review.Deliverables.SelectMany(deliverable => deliverable.Rounds.SelectMany(round => round.Verdicts
            .Select(verdict => new FeedEntry(verdict.At, null, null, new ReviewStep(headingOf(deliverable), round, verdict, deliverable.Verdicts, IsNumbered: deliverable.Rounds.Count > 1)))
            .Concat((round.GitHubReviews ?? [])
                .Select(reviewed => new FeedEntry(reviewed.At, null, null, new ReviewStep(headingOf(deliverable), round, GitHubReview: reviewed, IsNumbered: deliverable.Rounds.Count > 1))))
            .Prepend(new FeedEntry(round.SubmittedAt, null, null, new ReviewStep(headingOf(deliverable), round, IsNumbered: deliverable.Rounds.Count > 1)))));

    /// <summary>Every round asked and every answer given on the Decision requests.</summary>
    public static IEnumerable<FeedEntry> Of(IEnumerable<DecisionRequestView> decisions) =>
        decisions.SelectMany(decision => decision.Rounds.SelectMany(round =>
        {
            bool isNumbered = decision.Rounds.Count > 1;
            FeedEntry asked = new(round.AskedAt, null, null, null, new DecisionStep(round, false, isNumbered));
            return round.DecidedAt is { } decidedAt ? [asked, new FeedEntry(decidedAt, null, null, null, new DecisionStep(round, true, isNumbered))] : new[] { asked };
        }));
}
