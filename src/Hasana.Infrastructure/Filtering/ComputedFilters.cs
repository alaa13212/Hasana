using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class ComputedFilters(HasanaDbContext db, IOwedAnswers owedAnswers) : IComputedFilters
{
    public async Task<Expression<Func<TaskItem, bool>>> WhoMustActAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken)
    {
        List<long> owedIds = new();
        foreach (long personId in personIds)
            owedIds.AddRange((await owedAnswers.ReadAsync(personId, cancellationToken)).Select(answer => answer.TaskId));

        Expression<Func<TaskItem, bool>> assigned = task => task.ClosedAt == null && task.AssigneeId != null && personIds.Contains(task.AssigneeId.Value);
        Expression<Func<TaskItem, bool>> owes = task => owedIds.Contains(task.Id);
        Expression<Func<TaskItem, bool>> asked = task => task.ClosedAt == null && task.QuestionAskedById != null && task.RequesterId != null && personIds.Contains(task.RequesterId.Value);
        return assigned.And(TaskWaits.IS_WAITING_ON_OTHERS.Not()).Or(owes).Or(asked);
    }

    public async Task<Expression<Func<TaskItem, bool>>> ReviewStateAsync(IReadOnlyList<string> states, FilterRun run, CancellationToken cancellationToken)
    {
        HashSet<ReviewState> wanted = states.Select(Enum.Parse<ReviewState>).ToHashSet();
        List<long> matched = (await ReadReviewsAsync(Readable(run), cancellationToken)).Where(review => wanted.Contains(StateOf(review))).Select(review => review.TaskId).ToList();
        bool isUnaskedWanted = wanted.Contains(ReviewState.NotAsked);
        return task => matched.Contains(task.Id) || (isUnaskedWanted && task.Review == null);
    }

    public async Task<Expression<Func<TaskItem, bool>>> StaleApprovalsAsync(FilterRun run, CancellationToken cancellationToken)
    {
        List<long> matched = (await ReadReviewsAsync(Readable(run).Where(task => task.ClosedAt == null), cancellationToken))
            .Where(review => review.Deliverables.Any(HasStaleApproval))
            .Select(review => review.TaskId)
            .ToList();
        return task => matched.Contains(task.Id);
    }

    public async Task<Expression<Func<TaskItem, bool>>> CountAsync(CountTest test, FilterRun run, CancellationToken cancellationToken)
    {
        Dictionary<long, int> counts = test.Field == FilterField.RoundCount
            ? await ReadRoundCountsAsync(Readable(run), cancellationToken)
            : await ReadWaitDaysAsync(run, cancellationToken);
        List<long> matched = counts.Where(count => test.Passes(count.Value)).Select(count => count.Key).ToList();
        List<long> counted = counts.Keys.ToList();
        bool isNonePassing = test.Passes(0);
        return task => matched.Contains(task.Id) || (isNonePassing && !counted.Contains(task.Id));
    }

    private IQueryable<TaskItem> Readable(FilterRun run)
    {
        IQueryable<TaskItem> tasks = db.Tasks.Where(run.Scope.Tasks);
        return run.ProjectId is { } projectId ? tasks.Where(task => task.Homes.Any(home => home.ProjectId == projectId)) : tasks;
    }

    private Task<List<WorkReview>> ReadReviewsAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken) =>
        db.WorkReviews.AsNoTracking()
            .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Reviewers)
            .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts)
            .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.PullRequest)
            .Where(review => tasks.Any(task => task.Id == review.TaskId))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    private static ReviewState StateOf(WorkReview review) => review.Outcome switch
    {
        ReviewOutcome.Approved => ReviewState.Approved,
        ReviewOutcome.ChangesRequested => ReviewState.ChangesRequested,
        ReviewOutcome.Rejected => ReviewState.Rejected,
        _ => review.IsWaiting ? ReviewState.Waiting : ReviewState.Withdrawn,
    };

    private static bool HasStaleApproval(Deliverable deliverable) =>
        deliverable.IsPending && !deliverable.IsMirrored
        && deliverable.Reviewers.Any(reviewer => deliverable.IsApprovedBeforeChange(reviewer.PersonId) && deliverable.StandingOf(reviewer.PersonId) != Verdict.Approve);

    private async Task<Dictionary<long, int>> ReadRoundCountsAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken)
    {
        List<RoundNumber> reviewed = await db.ReviewRounds.Where(round => tasks.Any(task => task.Id == round.Deliverable.Review.TaskId))
            .Select(round => new RoundNumber(round.Deliverable.Review.TaskId, round.Number))
            .ToListAsync(cancellationToken);
        List<RoundNumber> decided = await db.DecisionRounds.Where(round => tasks.Any(task => task.Id == round.Request.TaskId))
            .Select(round => new RoundNumber(round.Request.TaskId, round.Number))
            .ToListAsync(cancellationToken);
        return reviewed.Concat(decided).GroupBy(round => round.TaskId).ToDictionary(group => group.Key, group => group.Max(round => round.Number));
    }

    private async Task<Dictionary<long, int>> ReadWaitDaysAsync(FilterRun run, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> tasks = Readable(run);
        List<DueDatePause> pauses = await db.DueDatePauses.AsNoTracking().Where(pause => tasks.Any(task => task.Id == pause.TaskId)).ToListAsync(cancellationToken);
        return pauses.GroupBy(pause => pause.TaskId).ToDictionary(
            group => group.Key,
            group => group.Sum(pause => run.Calendar.WorkingDaysBetween(run.Calendar.DayOf(pause.PausedAt), run.Calendar.DayOf(pause.ResumedAt ?? run.Calendar.Now))));
    }

    private sealed record RoundNumber(long TaskId, int Number);
}
