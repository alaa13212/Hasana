using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.MyWork;

namespace Hasana.Infrastructure.Filtering;

internal sealed class ComputedFilters(HasanaDbContext db, IOwedAnswers owedAnswers) : IComputedFilters
{
    public async Task<Expression<Func<TaskItem, bool>>> WhoMustActAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        IQueryable<OwedAnswer>? owed = null;
        foreach (long personId in personIds)
        {
            IQueryable<OwedAnswer> ofPerson = await owedAnswers.QueryAsync(personId, cancellationToken);
            owed = owed is null ? ofPerson : owed.Concat(ofPerson);
        }

        Expression<Func<TaskItem, bool>> assigned = task => task.ClosedAt == null && task.AssigneeId != null && personIds.Contains(task.AssigneeId.Value);
        Expression<Func<TaskItem, bool>> asked = TaskWaits.HAS_QUESTION_FOR_REQUESTER.And(task => task.ClosedAt == null && personIds.Contains(task.Requester!.Id));
        Expression<Func<TaskItem, bool>> acts = assigned.And(TaskWaits.IS_WAITING_ON_OTHERS.Not()).Or(asked);
        return owed is null ? acts : acts.Or(task => owed.Any(answer => answer.TaskId == task.Id));
    }

    public Expression<Func<TaskItem, bool>> ReviewStates(FilterCondition condition)
    {
        List<ReviewState> states = condition.Named<ReviewState>();
        bool isUnaskedWanted = states.Contains(ReviewState.NotAsked);
        return task => (isUnaskedWanted && task.Review == null) || (task.Review != null && states.Contains(task.Review.State));
    }

    public Expression<Func<TaskItem, bool>> ExpectedOutcomes(FilterCondition condition)
    {
        List<ExpectedOutcome> outcomes = condition.Named<ExpectedOutcome>();
        bool isMissingWanted = outcomes.Contains(ExpectedOutcome.SomeMissing);
        bool isDeliveredWanted = outcomes.Contains(ExpectedOutcome.AllDelivered);
        IQueryable<ExpectedDeliverable> missing = db.ExpectedDeliverables.Where(ExpectedProgress.IS_MISSING);
        IQueryable<ExpectedDeliverable> delivered = db.ExpectedDeliverables.Where(ExpectedProgress.IS_DELIVERED);
        return task => (isMissingWanted && missing.Any(item => item.TaskId == task.Id))
                       || (isDeliveredWanted && delivered.Any(item => item.TaskId == task.Id) && !missing.Any(item => item.TaskId == task.Id));
    }

    public Expression<Func<TaskItem, bool>> StaleApprovals() => task => task.ClosedAt == null && task.Review != null && task.Review.HasStaleApproval;

    public Expression<Func<TaskItem, int>> LatestRound()
    {
        IQueryable<ReviewRound> reviewed = db.ReviewRounds;
        IQueryable<DecisionRound> decided = db.DecisionRounds;
        return task => reviewed.Where(round => round.Deliverable.Review.TaskId == task.Id).Select(round => round.Number)
            .Concat(decided.Where(round => round.Request.TaskId == task.Id).Select(round => round.Number))
            .Max(number => (int?)number) ?? 0;
    }

    public Expression<Func<TaskItem, int>> WaitedDays(FilterRun run)
    {
        IQueryable<DueDatePause> pauses = db.DueDatePauses;
        DateTimeOffset now = run.Calendar.Now;
        return task => pauses.Where(pause => pause.TaskId == task.Id)
            .Sum(pause => CalendarFunctions.WorkingDays(pause.PausedAt, pause.ResumedAt ?? now));
    }
}
