using Hasana.Application.MyWork;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskWaits(HasanaDbContext db) : IMyTaskWaits
{
    public async Task<ILookup<long, WaitedOn>> ReadAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return Enumerable.Empty<Wait>().ToLookup(wait => wait.TaskId, wait => new WaitedOn(wait.Name));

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
            .. await db.Tasks.Where(task => taskIds.Contains(task.Id) && task.QuestionAskedById != null && task.Requester != null && task.Requester.DeactivatedAt == null)
                .Select(task => new Wait(task.Id, task.Requester!.Name)).ToListAsync(cancellationToken),
            .. await db.Dependencies.Where(Dependency.IS_HOLDING).Where(link => taskIds.Contains(link.BlockedTaskId))
                .OrderBy(link => link.BlockingTaskId)
                .Select(link => new Wait(link.BlockedTaskId, readable.Any(task => task.Id == link.BlockingTaskId) ? link.BlockingTask.Name : null)).ToListAsync(cancellationToken),
        ];
        return waits.Distinct().ToLookup(wait => wait.TaskId, wait => new WaitedOn(wait.Name));
    }

    private sealed record Wait(long TaskId, string? Name);
}
