using Hasana.Application.Jobs;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Gives each task that waited for the person to its Author, or back to them, and each they asked a review or decision on to the lead of its team where that is stalled, as their account now stands.</summary>
internal sealed class RecheckReviewsHandler(HasanaDbContext db, IWorkChanges changes, ITaskReviews reviews, IReviewFollowUp followUp, IChangeActor actor) : IJobHandler<RecheckReviews>
{
    public async Task HandleAsync(RecheckReviews job, CancellationToken cancellationToken)
    {
        actor.ActAs(SystemActor.HASANA);
        List<long> taskIds = await db.Tasks
            .Where(task => task.ClosedAt == null
                           && (task.Review!.Deliverables.Any(deliverable => deliverable.Reviewers.Any(reviewer => reviewer.PersonId == job.PersonId)
                                                                           || deliverable.Rounds.Any(round => round.AuthorId == job.PersonId && round.EndedAt == null))
                               || task.DecisionRequests.Any(request => request.Rounds.Any(round => (round.DeciderId == job.PersonId || round.AuthorId == job.PersonId) && round.EndedAt == null && round.Outcome == null))))
            .OrderBy(task => task.Id).Select(task => task.Id)
            .ToListAsync(cancellationToken);
        foreach (long taskId in taskIds)
            await changes.ChangeTasksAsync([taskId], () => RecheckAsync(taskId, cancellationToken), cancellationToken);
    }

    private async Task RecheckAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem? task = await db.Tasks.Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || task.IsClosed)
            return;

        await followUp.ApplyAsync(task, new ReviewedTask(task, await reviews.FindStateAsync(task, cancellationToken)).FollowPeople(), cancellationToken);
    }
}
