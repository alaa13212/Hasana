using Hasana.Application.Jobs;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Gives each task that waited for the person to its Author, or back to them, and each stalled one whose Author is deactivated to the leads of its team, as accounts, seats, teams and assignees now stand.</summary>
internal sealed class RecheckReviewsHandler(HasanaDbContext db, IWorkChanges changes, ITaskReviews reviews, IReviewFollowUp followUp, IChangeActor actor) : IJobHandler<RecheckReviews>
{
    public async Task HandleAsync(RecheckReviews job, CancellationToken cancellationToken)
    {
        actor.ActAs(SystemActor.HASANA);
        SortedSet<long> taskIds = [.. job.TaskIds];
        long[] teamIds = job.TeamIds;
        if (job.PersonId is { } personId)
        {
            taskIds.UnionWith(await FindAskingAsync(personId, cancellationToken));
            teamIds = await db.TeamMemberships.Where(seat => seat.PersonId == personId && seat.Role == TeamRole.Lead).Select(seat => seat.TeamId).ToArrayAsync(cancellationToken);
        }

        taskIds.UnionWith(await FindLeftToLeadsAsync(teamIds, cancellationToken));
        foreach (long taskId in taskIds)
            await changes.ChangeTasksAsync([taskId], () => RecheckAsync(taskId, cancellationToken), cancellationToken);
    }

    /// <summary>The ids of the open tasks with a review or decision that asks the person with <paramref name="personId" /> or was asked by them.</summary>
    private Task<List<long>> FindAskingAsync(long personId, CancellationToken cancellationToken) =>
        db.Tasks
            .Where(task => task.ClosedAt == null
                           && (task.Review!.Deliverables.Any(deliverable => deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId)
                                                                           || deliverable.Rounds.Any(round => round.AuthorId == personId && round.EndedAt == null))
                               || task.DecisionRequests.Any(request => request.Rounds.Any(round => (round.DeciderId == personId || round.AuthorId == personId) && round.EndedAt == null && round.Outcome == null))))
            .Select(task => task.Id)
            .ToListAsync(cancellationToken);

    /// <summary>The ids of the tasks of the teams with <paramref name="teamIds" /> and of those below them that their leads may have the move on.</summary>
    private async Task<List<long>> FindLeftToLeadsAsync(long[] teamIds, CancellationToken cancellationToken)
    {
        if (teamIds.Length == 0)
            return [];

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] reachedIds = teamIds.Where(tree.Contains).SelectMany(tree.SelfAndBelow).Distinct().ToArray();
        return await db.Tasks.PossiblyLeftToLeads().Where(task => reachedIds.Contains(task.AssigneeTeamId ?? task.Project.TeamId)).Select(task => task.Id).ToListAsync(cancellationToken);
    }

    private async Task RecheckAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem? task = await db.Tasks.Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || task.IsClosed)
            return;

        await followUp.ApplyAsync(task, new ReviewedTask(task, await reviews.FindStateAsync(task, cancellationToken)).FollowPeople(), cancellationToken);
    }
}
