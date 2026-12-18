using Hasana.Application.MyWork;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class OwedAnswers(HasanaDbContext db) : IOwedAnswers
{
    public async Task<IReadOnlyList<OwedAnswer>> ReadAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        List<Deliverable> deliverables = await db.Deliverables.AsNoTracking()
            .Include(deliverable => deliverable.Review)
            .Include(deliverable => deliverable.Reviewers)
            .Include(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts)
            .Include(deliverable => deliverable.PullRequest)
            .Where(deliverable => deliverable.Review.Task.ClosedAt == null && deliverable.Reviewers.Any(reviewer => personIds.Contains(reviewer.PersonId)))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        List<DecisionRequest> decisions = await db.DecisionRequests.AsNoTracking()
            .Include(decision => decision.Rounds)
            .Where(decision => decision.Task.ClosedAt == null
                               && decision.Rounds.Any(round => round.EndedAt == null && round.Outcome == null && round.DeciderId != null && personIds.Contains(round.DeciderId.Value)))
            .ToListAsync(cancellationToken);
        return
        [
            .. deliverables.Where(deliverable => personIds.Any(deliverable.IsOwedBy))
                .Select(deliverable => new OwedAnswer(deliverable.Review.TaskId, OwedKind.Review, deliverable.CurrentRound.DueDate, deliverable.CurrentRound.SubmittedAt)),
            .. decisions.Where(decision => personIds.Any(decision.IsOwedBy))
                .Select(decision => new OwedAnswer(decision.TaskId, OwedKind.Decision, decision.CurrentRound.AnswerBy, decision.CurrentRound.AskedAt)),
        ];
    }
}
