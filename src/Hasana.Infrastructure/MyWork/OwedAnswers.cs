using System.Linq.Expressions;
using Hasana.Application.MyWork;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.MyWork;

internal sealed class OwedAnswers(HasanaDbContext db) : IOwedAnswers
{
    public async Task<IQueryable<OwedAnswer>> QueryAsync(long personId, CancellationToken cancellationToken)
    {
        long[] teams = await db.ReadRoutedTeamsAsync(personId, cancellationToken);
        Expression<Func<ReviewRound, bool>> isReviewOfTeams = round =>
            round.Deliverable.TeamId != null && teams.Contains(round.Deliverable.TeamId.Value) && round.AuthorId != personId;
        Expression<Func<DecisionRound, bool>> isDecisionOfTeams = round => round.TeamId != null && teams.Contains(round.TeamId.Value) && round.AuthorId != personId;
        IQueryable<OwedAnswer> reviews = db.WaitingReviewRounds().Where(WaitingRoundExtensions.VerdictWantedFrom(personId).Or(isReviewOfTeams))
            .Select(round => new OwedAnswer { TaskId = round.Deliverable.Review.TaskId, Kind = OwedKind.Review, DueDate = round.DueDate, AskedAt = round.SubmittedAt });
        IQueryable<OwedAnswer> decisions = db.WaitingDecisionRounds().Where(WaitingRoundExtensions.DecisionWantedFrom(personId).Or(isDecisionOfTeams))
            .Select(round => new OwedAnswer { TaskId = round.Request.TaskId, Kind = OwedKind.Decision, DueDate = round.AnswerBy, AskedAt = round.AskedAt });
        return reviews.Concat(decisions);
    }
}
