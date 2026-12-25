using System.Linq.Expressions;
using Hasana.Application.MyWork;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class OwedAnswers(HasanaDbContext db, IVisibility visibility) : IOwedAnswers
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
        ReadScope scope = await visibility.GetScopeOfAsync(personId, cancellationToken);
        IQueryable<OwedAnswer> wizardRounds = db.WaitingWizardAsks().Where(ask => ask.PersonId == personId && db.Tasks.Where(scope.Tasks).Any(task => task.Id == ask.TaskId))
            .Select(ask => new OwedAnswer { TaskId = ask.TaskId, Kind = OwedKind.WizardRound, DueDate = null, AskedAt = ask.AskedAt });
        return reviews.Concat(decisions).Concat(wizardRounds);
    }

    public async Task<IReadOnlyList<WaitingAnswer>> ReadWaitingAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken)
    {
        IQueryable<long> routed = db.WaitingReviewRounds().Where(round => round.Deliverable.TeamId != null && teamIds.Contains(round.Deliverable.TeamId.Value)).Select(round => round.Deliverable.Review.TaskId)
            .Concat(db.WaitingDecisionRounds().Where(round => round.TeamId != null && teamIds.Contains(round.TeamId.Value)).Select(round => round.Request.TaskId));
        List<WaitingAnswer> reviews = await db.WaitingReviewRounds()
            .Where(round => taskIds.Contains(round.Deliverable.Review.TaskId) || routed.Contains(round.Deliverable.Review.TaskId))
            .Select(round => new WaitingAnswer
            {
                TaskId = round.Deliverable.Review.TaskId,
                AuthorId = round.AuthorId,
                TeamId = round.Deliverable.TeamId,
                AskedAt = round.SubmittedAt,
                ReviewerIds = round.Deliverable.Reviewers.Where(reviewer => reviewer.IsAwaited).Select(reviewer => reviewer.PersonId).ToList(),
            })
            .ToListAsync(cancellationToken);
        List<WaitingAnswer> decisions = await db.WaitingDecisionRounds()
            .Where(round => taskIds.Contains(round.Request.TaskId) || routed.Contains(round.Request.TaskId))
            .Select(round => new WaitingAnswer { TaskId = round.Request.TaskId, AuthorId = round.AuthorId, TeamId = round.TeamId, AskedAt = round.AskedAt, AnswererId = round.DeciderId })
            .ToListAsync(cancellationToken);
        List<WaitingAnswer> wizardRounds = await db.WaitingWizardAsks().Where(ask => taskIds.Contains(ask.TaskId))
            .Select(ask => new WaitingAnswer { TaskId = ask.TaskId, AuthorId = ask.AskedById, TeamId = null, AskedAt = ask.AskedAt, AnswererId = ask.PersonId })
            .ToListAsync(cancellationToken);
        return [.. reviews, .. decisions, .. wizardRounds];
    }
}
