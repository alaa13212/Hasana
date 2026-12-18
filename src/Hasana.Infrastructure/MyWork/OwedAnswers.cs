using Hasana.Application.MyWork;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.MyWork;

internal sealed class OwedAnswers(HasanaDbContext db) : IOwedAnswers
{
    public async Task<IQueryable<OwedAnswer>> QueryAsync(long personId, CancellationToken cancellationToken)
    {
        long[] teams = await db.ReadRoutedTeamsAsync(personId, cancellationToken);
        IQueryable<OwedAnswer> reviews =
            from deliverable in db.Deliverables
            where deliverable.Review.Task.ClosedAt == null
                  && (deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId && reviewer.IsAwaited)
                      || (deliverable.IsAwaited && deliverable.TeamId != null && teams.Contains(deliverable.TeamId.Value)
                          && deliverable.Rounds.OrderByDescending(round => round.Number).First().AuthorId != personId))
            from round in deliverable.Rounds.OrderByDescending(round => round.Number).Take(1)
            select new OwedAnswer { TaskId = deliverable.Review.TaskId, Kind = OwedKind.Review, DueDate = round.DueDate, AskedAt = round.SubmittedAt };
        IQueryable<OwedAnswer> decisions =
            from decision in db.DecisionRequests
            where decision.Task.ClosedAt == null
            from round in decision.Rounds
            where round.EndedAt == null && round.Outcome == null
                                        && (round.DeciderId == personId || (round.TeamId != null && teams.Contains(round.TeamId.Value) && round.AuthorId != personId))
            select new OwedAnswer { TaskId = decision.TaskId, Kind = OwedKind.Decision, DueDate = round.AnswerBy, AskedAt = round.AskedAt };
        return reviews.Concat(decisions);
    }
}
