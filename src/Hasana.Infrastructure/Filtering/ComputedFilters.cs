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

        IQueryable<OwedAnswer> owedByAny = owed ?? Enumerable.Empty<OwedAnswer>().AsQueryable();
        Expression<Func<TaskItem, bool>> assigned = task => task.ClosedAt == null && task.AssigneeId != null && personIds.Contains(task.AssigneeId.Value);
        Expression<Func<TaskItem, bool>> owes = task => task.ClosedAt == null && owedByAny.Any(answer => answer.TaskId == task.Id);
        Expression<Func<TaskItem, bool>> asked = task => task.ClosedAt == null && task.QuestionAskedById != null && task.RequesterId != null && personIds.Contains(task.RequesterId.Value);
        return assigned.And(TaskWaits.IS_WAITING_ON_OTHERS.Not()).Or(owes).Or(asked);
    }

    public Expression<Func<TaskItem, bool>> ReviewStates(FilterCondition condition)
    {
        List<ReviewState> states = condition.Named<ReviewState>();
        bool isUnaskedWanted = states.Contains(ReviewState.NotAsked);
        return task => (isUnaskedWanted && task.Review == null) || (task.Review != null && states.Contains(task.Review.State));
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
