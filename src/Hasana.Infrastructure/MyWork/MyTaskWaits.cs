using Hasana.Application.MyWork;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskWaits(HasanaDbContext db) : IMyTaskWaits
{
    /// <summary>The entries of a blocked task's activity that make it wait on another.</summary>
    private static readonly ActivityKind[] LINKINGS = [ActivityKind.BlockingTaskAdded, ActivityKind.BlockingTaskTypeChanged];

    public async Task<ILookup<long, WaitedOn>> ReadAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return Enumerable.Empty<Wait>().ToLookup(wait => wait.TaskId, wait => wait.On);

        IQueryable<Deliverable> deliverables = db.WaitingReviewRounds().Where(round => taskIds.Contains(round.Deliverable.Review.TaskId)).Select(round => round.Deliverable);
        IQueryable<DecisionRound> decisions = db.WaitingDecisionRounds().Where(round => taskIds.Contains(round.Request.TaskId));
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        List<Wait> waits =
        [
            .. await deliverables.SelectMany(deliverable => deliverable.Reviewers.Where(reviewer => reviewer.IsAwaited), (deliverable, reviewer) => new { deliverable.Review.TaskId, reviewer.Person.Name })
                .Concat(decisions.Where(round => round.Decider != null).Select(round => new { round.Request.TaskId, round.Decider!.Name }))
                .Concat(deliverables.Where(deliverable => deliverable.Team != null).Select(deliverable => new { deliverable.Review.TaskId, deliverable.Team!.Name }))
                .Concat(decisions.Where(round => round.Team != null).Select(round => new { round.Request.TaskId, round.Team!.Name }))
                .Distinct().OrderBy(wait => wait.Name)
                .Select(wait => new Wait(wait.TaskId, wait.Name)).ToListAsync(cancellationToken),
            .. await db.Tasks.Where(TaskWaits.HAS_QUESTION_FOR_REQUESTER).Where(task => taskIds.Contains(task.Id))
                .Select(task => new Wait(task.Id, task.Requester!.Name)).ToListAsync(cancellationToken),
            .. (await db.Dependencies.Where(Dependency.IS_HOLDING).Where(link => taskIds.Contains(link.BlockedTaskId))
                    .Select(link => new Wait(link.BlockedTaskId, readable.Any(task => task.Id == link.BlockingTaskId) ? link.BlockingTask.Name : null, link.BlockingTaskId)).ToListAsync(cancellationToken))
                .OrderBy(wait => wait.Name is null).ThenBy(wait => wait.Name, StringComparer.Ordinal).ThenBy(wait => wait.On.TaskId),
        ];
        return waits.DistinctBy(wait => (wait.TaskId, wait.On)).ToLookup(wait => wait.TaskId, wait => wait.On);
    }

    public async Task<IReadOnlyDictionary<long, DateTimeOffset>> ReadSinceAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return new Dictionary<long, DateTimeOffset>();

        List<Beginning> beginnings =
        [
            .. await db.WaitingReviewRounds().Where(round => taskIds.Contains(round.Deliverable.Review.TaskId))
                .Select(round => new Beginning(round.Deliverable.Review.TaskId, round.SubmittedAt)).ToListAsync(cancellationToken),
            .. await db.WaitingDecisionRounds().Where(round => taskIds.Contains(round.Request.TaskId))
                .Select(round => new Beginning(round.Request.TaskId, round.AskedAt)).ToListAsync(cancellationToken),
            .. await db.Tasks.Where(TaskWaits.HAS_QUESTION_FOR_REQUESTER).Where(task => taskIds.Contains(task.Id))
                .Select(task => new Beginning(
                    task.Id, db.TaskActivities.Where(entry => entry.TaskId == task.Id && entry.Kind == ActivityKind.AskedRequester).Max(entry => (DateTimeOffset?)entry.At) ?? task.CreatedAt))
                .ToListAsync(cancellationToken),
            .. await ReadHoldsAsync(taskIds, cancellationToken),
        ];
        return beginnings.GroupBy(beginning => beginning.TaskId).ToDictionary(ofTask => ofTask.Key, ofTask => ofTask.Min(beginning => beginning.At));
    }

    /// <summary>When each open blocking task began to hold each of <paramref name="taskIds" /> back.</summary>
    private async Task<IEnumerable<Beginning>> ReadHoldsAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        List<Hold> holds = await db.Dependencies.Where(Dependency.IS_HOLDING).Where(link => taskIds.Contains(link.BlockedTaskId))
            .Select(link => new Hold(
                link.BlockedTaskId,
                db.TaskActivities.Where(entry => entry.TaskId == link.BlockedTaskId && entry.TargetId == link.BlockingTaskId && LINKINGS.Contains(entry.Kind)).Max(entry => (DateTimeOffset?)entry.At),
                db.TaskActivities
                    .Where(entry => (entry.TaskId == link.BlockingTaskId || entry.TaskId == link.BlockedTaskId) && entry.Kind == ActivityKind.StatusChanged
                                                                        && WorkStatusExtensions.CLOSED_NAMES.Contains(entry.From!) && !WorkStatusExtensions.CLOSED_NAMES.Contains(entry.To!))
                    .Max(entry => (DateTimeOffset?)entry.At),
                link.BlockedTask.CreatedAt,
                link.BlockingTask.CreatedAt))
            .ToListAsync(cancellationToken);
        return holds.Select(hold => new Beginning(hold.BlockedTaskId, new[] { hold.LinkedAt, hold.ReopenedAt, hold.BlockedAddedAt, hold.BlockingAddedAt }.OfType<DateTimeOffset>().Max()));
    }

    /// <summary>The moment one wait of a task began.</summary>
    private sealed record Beginning(long TaskId, DateTimeOffset At);

    /// <summary>The moments a link that holds a task back may have begun to: when it was made, and when either of its tasks was last reopened, both null for never recorded, and when its tasks were added.</summary>
    private sealed record Hold(long BlockedTaskId, DateTimeOffset? LinkedAt, DateTimeOffset? ReopenedAt, DateTimeOffset BlockedAddedAt, DateTimeOffset BlockingAddedAt);

    /// <summary>What a task waits on, by its name: a person, a team or, with <paramref name="BlockingTaskId" />, a task, whose name is null when the reader may not read it.</summary>
    private sealed record Wait(long TaskId, string? Name, long? BlockingTaskId = null)
    {
        public WaitedOn On => WaitedOn.Of(Name, BlockingTaskId);
    }
}
