using System.Linq.Expressions;
using Hasana.Application.MyWork;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class OwedAnswers(HasanaDbContext db, IVisibility visibility) : IOwedAnswers
{
    public async Task<IQueryable<OwedAnswer>> QueryAsync(long personId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeOfAsync(personId, cancellationToken);
        return await QueryAsync(personId, ask => db.Tasks.Where(scope.Tasks).Any(task => task.Id == ask.TaskId), cancellationToken);
    }

    public Task<IQueryable<OwedAnswer>> QueryAskedAsync(long personId, CancellationToken cancellationToken) => QueryAsync(personId, _ => true, cancellationToken);

    public async Task<IReadOnlyList<WaitingAnswer>> ReadWaitingAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken)
    {
        IQueryable<long> routed = db.WaitingReviewRounds().Where(round => round.Deliverable.TeamId != null && teamIds.Contains(round.Deliverable.TeamId.Value)).Select(round => round.Deliverable.Review.TaskId)
            .Concat(db.WaitingDecisionRounds().Where(round => round.TeamId != null && teamIds.Contains(round.TeamId.Value)).Select(round => round.Request.TaskId));
        List<WaitingAnswer> reviews = await db.WaitingReviewRounds()
            .Where(round => taskIds.Contains(round.Deliverable.Review.TaskId) || routed.Contains(round.Deliverable.Review.TaskId))
            .Select(round => new WaitingAnswer
            {
                TaskId = round.Deliverable.Review.TaskId,
                Kind = OwedKind.Review,
                ItemId = round.DeliverableId,
                DueDate = round.DueDate,
                AuthorId = round.AuthorId,
                TeamId = round.Deliverable.TeamId,
                AskedAt = round.SubmittedAt,
                ReviewerIds = round.Deliverable.Reviewers.Where(reviewer => reviewer.IsAwaited).Select(reviewer => reviewer.PersonId).ToList(),
            })
            .ToListAsync(cancellationToken);
        List<WaitingAnswer> decisions = await db.WaitingDecisionRounds()
            .Where(round => taskIds.Contains(round.Request.TaskId) || routed.Contains(round.Request.TaskId))
            .Select(round => new WaitingAnswer
            {
                TaskId = round.Request.TaskId,
                Kind = OwedKind.Decision,
                ItemId = round.RequestId,
                DueDate = round.AnswerBy,
                AuthorId = round.AuthorId,
                TeamId = round.TeamId,
                AskedAt = round.AskedAt,
                AnswererId = round.DeciderId,
            })
            .ToListAsync(cancellationToken);
        List<WaitingAnswer> wizardRounds = await db.WaitingWizardAsks().Where(ask => taskIds.Contains(ask.TaskId))
            .Select(ask => new WaitingAnswer
            {
                TaskId = ask.TaskId,
                Kind = OwedKind.WizardRound,
                ItemId = ask.RoundId,
                DueDate = null,
                AuthorId = ask.AskedById,
                TeamId = null,
                AskedAt = ask.AskedAt,
                AnswererId = ask.PersonId,
            })
            .ToListAsync(cancellationToken);
        return [.. reviews, .. decisions, .. wizardRounds, .. await ReadStalledAsync(taskIds, teamIds, cancellationToken)];
    }

    public async Task<WaitingAnswers> ReadOwedAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        IReadOnlyList<WaitingAnswer> answers = await ReadWaitingAsync(taskIds, [], cancellationToken);
        long[] teamIds = answers.Select(answer => answer.TeamId).OfType<long>().Distinct().ToArray();
        return new WaitingAnswers(answers, teamIds.Length == 0 ? new Dictionary<long, long[]>() : await db.ReadRoutersAsync(teamIds, exceptPersonId: null, cancellationToken));
    }

    /// <summary>What the leads have to ask somebody else for on the open tasks among <paramref name="taskIds" /> and those of the teams with <paramref name="teamIds" />.</summary>
    private async Task<IReadOnlyList<WaitingAnswer>> ReadStalledAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken)
    {
        List<StalledRound> stalled =
        [
            .. await db.StalledReviewRounds()
                .Select(round => new StalledRound
                {
                    TaskId = round.Deliverable.Review.TaskId,
                    TeamId = round.Deliverable.Review.Task.AssigneeTeamId ?? round.Deliverable.Review.Task.Project.TeamId,
                    ItemId = round.DeliverableId,
                    AuthorId = round.AuthorId,
                    AskedAt = round.SubmittedAt,
                    ToldIds = round.Deliverable.StallToldIds,
                })
                .Where(round => taskIds.Contains(round.TaskId) || teamIds.Contains(round.TeamId)).ToListAsync(cancellationToken),
            .. await db.StalledDecisionRounds()
                .Select(round => new StalledRound
                {
                    TaskId = round.Request.TaskId,
                    TeamId = round.Request.Task.AssigneeTeamId ?? round.Request.Task.Project.TeamId,
                    ItemId = round.RequestId,
                    AuthorId = round.AuthorId,
                    AskedAt = round.AskedAt,
                    ToldIds = round.Request.StallToldIds,
                })
                .Where(round => taskIds.Contains(round.TaskId) || teamIds.Contains(round.TeamId)).ToListAsync(cancellationToken),
        ];
        Dictionary<long, long[]> leads = await db.ReadNearestLeadsAsync(stalled.Select(round => round.TeamId).Distinct().ToArray(), cancellationToken);
        return stalled.Select(round => new WaitingAnswer
        {
            TaskId = round.TaskId,
            Kind = OwedKind.StalledAsk,
            ItemId = round.ItemId,
            DueDate = null,
            AuthorId = round.AuthorId,
            TeamId = null,
            AskedAt = round.AskedAt,
            LeadIds = leads[round.TeamId].Intersect(round.ToldIds).ToList(),
        }).ToList();
    }

    /// <summary>What <see cref="QueryAsync(long, CancellationToken)" /> finds, of the answers to Wizard rounds those that <paramref name="isAskKept" /> passes.</summary>
    private async Task<IQueryable<OwedAnswer>> QueryAsync(long personId, Expression<Func<WizardAsk, bool>> isAskKept, CancellationToken cancellationToken)
    {
        long[] teams = await db.ReadRoutedTeamsAsync(personId, cancellationToken);
        Expression<Func<ReviewRound, bool>> isReviewOfTeams = round =>
            round.Deliverable.TeamId != null && teams.Contains(round.Deliverable.TeamId.Value) && round.AuthorId != personId;
        Expression<Func<DecisionRound, bool>> isDecisionOfTeams = round => round.TeamId != null && teams.Contains(round.TeamId.Value) && round.AuthorId != personId;
        IQueryable<OwedAnswer> reviews = db.WaitingReviewRounds().Where(WaitingRoundExtensions.VerdictWantedFrom(personId).Or(isReviewOfTeams))
            .Select(round => new OwedAnswer { TaskId = round.Deliverable.Review.TaskId, Kind = OwedKind.Review, DueDate = round.DueDate, AskedAt = round.SubmittedAt });
        IQueryable<OwedAnswer> decisions = db.WaitingDecisionRounds().Where(WaitingRoundExtensions.DecisionWantedFrom(personId).Or(isDecisionOfTeams))
            .Select(round => new OwedAnswer { TaskId = round.Request.TaskId, Kind = OwedKind.Decision, DueDate = round.AnswerBy, AskedAt = round.AskedAt });
        IQueryable<OwedAnswer> wizardRounds = db.WaitingWizardAsks().Where(ask => ask.PersonId == personId).Where(isAskKept)
            .Select(ask => new OwedAnswer { TaskId = ask.TaskId, Kind = OwedKind.WizardRound, DueDate = null, AskedAt = ask.AskedAt });
        IQueryable<OwedAnswer> answers = reviews.Concat(decisions).Concat(wizardRounds);
        long[] led = await db.ReadLedTeamsAsync(personId, cancellationToken);
        if (led.Length == 0)
            return answers;

        IQueryable<OwedAnswer> stalledReviews = db.StalledReviewRounds()
            .Where(round => round.Deliverable.StallToldIds.Contains(personId) && led.Contains(round.Deliverable.Review.Task.AssigneeTeamId ?? round.Deliverable.Review.Task.Project.TeamId))
            .Select(round => new OwedAnswer { TaskId = round.Deliverable.Review.TaskId, Kind = OwedKind.StalledAsk, DueDate = null, AskedAt = round.SubmittedAt });
        IQueryable<OwedAnswer> stalledDecisions = db.StalledDecisionRounds()
            .Where(round => round.Request.StallToldIds.Contains(personId) && led.Contains(round.Request.Task.AssigneeTeamId ?? round.Request.Task.Project.TeamId))
            .Select(round => new OwedAnswer { TaskId = round.Request.TaskId, Kind = OwedKind.StalledAsk, DueDate = null, AskedAt = round.AskedAt });
        return answers.Concat(stalledReviews).Concat(stalledDecisions);
    }

    /// <summary>A round the leads of the team with <see cref="TeamId" />, which its task is in, have the move on once they were told.</summary>
    private sealed class StalledRound
    {
        public required long TaskId { get; init; }

        public required long TeamId { get; init; }

        public required long ItemId { get; init; }

        public required long AuthorId { get; init; }

        public required DateTimeOffset AskedAt { get; init; }

        public required long[] ToldIds { get; init; }
    }
}
