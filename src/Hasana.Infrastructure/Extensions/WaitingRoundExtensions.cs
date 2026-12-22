using System.Linq.Expressions;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the Review and Decision rounds on open tasks that wait for an answer, and whose.</summary>
internal static class WaitingRoundExtensions
{
    /// <summary>The latest rounds of the deliverables a verdict is waited for on.</summary>
    public static IQueryable<ReviewRound> WaitingReviewRounds(this HasanaDbContext db) =>
        db.ReviewRounds.Where(round => round.Deliverable.IsAwaited && round.Deliverable.Review.Task.ClosedAt == null
                                                                   && !round.Deliverable.Rounds.Any(later => later.Number > round.Number));

    /// <summary>The rounds a decision is waited for on.</summary>
    public static IQueryable<DecisionRound> WaitingDecisionRounds(this HasanaDbContext db) =>
        db.DecisionRounds.Where(round => round.EndedAt == null && round.Outcome == null && round.Request.Task.ClosedAt == null);

    /// <summary>Whether a waiting round waits for the verdict of the person with <paramref name="personId" />.</summary>
    public static Expression<Func<ReviewRound, bool>> VerdictWantedFrom(long personId) =>
        round => round.Deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId && reviewer.IsAwaited);

    /// <summary>Whether a waiting round waits for the decision of the person with <paramref name="personId" />.</summary>
    public static Expression<Func<DecisionRound, bool>> DecisionWantedFrom(long personId) => round => round.DeciderId == personId;
}
