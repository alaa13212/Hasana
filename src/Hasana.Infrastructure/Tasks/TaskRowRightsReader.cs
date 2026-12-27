using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskRowRightsReader(HasanaDbContext db, IVisibility visibility, ITaskAccess access, ITaskHands hands, IProjectAccess projects, IDeletionRights deletionRights, ICurrentSession session) : ITaskRowRightsReader
{
    public async Task<IReadOnlyList<TaskRowRights>> ReadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> listed = db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id));
        List<RowStake> stakes = await listed
            .Select(task => new RowStake(task.Id, task.RequesterId, task.Project.TeamId, task.AssigneeTeamId, task.IsMilestone || task.Project.Kind == ProjectKind.Delivery))
            .ToListAsync(cancellationToken);
        IReadOnlySet<long> assigning = await hands.ListAssigningTeamsAsync(cancellationToken);
        Dictionary<long, TaskDateRights> dates = (await access.ReadDateRightsAsync(listed, null, cancellationToken)).ToDictionary(right => right.TaskId);
        List<long> ownTeams = await ReadOwnTeamsAsync(cancellationToken);
        Dictionary<TaskActs, IReadOnlySet<long>> allowed = await ReadAllowedAsync(scope, new ListedTasks(listed, stakes), cancellationToken);
        List<long> someTeams = await db.Teams.InUse().OrderBy(team => team.Id).Select(team => team.Id).Take(2).ToListAsync(cancellationToken);
        return stakes.Select(stake =>
        {
            bool canAssign = assigning.Contains(stake.AssigningTeamId);
            TaskActs acts = allowed.Where(act => act.Value.Contains(stake.Id)).Aggregate(TaskActs.None, (all, act) => all | act.Key);
            if (canAssign && ownTeams.Count > 0)
                acts |= TaskActs.TakeOn;

            if (someTeams.Any(teamId => teamId != stake.AssigneeTeamId))
                acts |= TaskActs.HandOff;

            long? ownTeamId = canAssign && ownTeams.Count > 0 && !ownTeams.Contains(stake.AssigningTeamId) ? ownTeams[0] : null;
            return TaskRowRights.From(stake.Id, new TaskRowReadout(canAssign, dates.GetValueOrDefault(stake.Id), acts, ownTeamId));
        }).ToList();
    }

    /// <summary>The ids of the teams that give the caller tasks, by name.</summary>
    private Task<List<long>> ReadOwnTeamsAsync(CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        return db.TeamMemberships.Assignable().Where(seat => seat.PersonId == callerId).OrderBy(seat => seat.Team.Name).ThenBy(seat => seat.TeamId).Select(seat => seat.TeamId).ToListAsync(cancellationToken);
    }

    /// <summary>The ids of the <paramref name="tasks" /> the caller may do each thing to that does not depend on whom they may assign.</summary>
    private async Task<Dictionary<TaskActs, IReadOnlySet<long>>> ReadAllowedAsync(ReadScope scope, ListedTasks tasks, CancellationToken cancellationToken)
    {
        (IQueryable<TaskItem> listed, IReadOnlyList<RowStake> stakes) = tasks;
        long callerId = session.RequirePersonId();
        IReadOnlySet<long> changeable = await access.FindChangeableAsync(listed, cancellationToken);
        IReadOnlySet<long> worked = await projects.WorkedAmongAsync(stakes.Select(stake => stake.OwningTeamId).Distinct(), cancellationToken);
        HashSet<long> onlyFromBelow = await IdsOfAsync(listed.Where(scope.TasksOnlyFromBelow), cancellationToken);
        return new Dictionary<TaskActs, IReadOnlySet<long>>
        {
            [TaskActs.Change] = changeable,
            [TaskActs.MarkMilestone] = stakes.Where(stake => stake.CanBeMilestone && changeable.Contains(stake.Id)).Select(stake => stake.Id).ToHashSet(),
            [TaskActs.Duplicate] = stakes.Where(stake => worked.Contains(stake.OwningTeamId)).Select(stake => stake.Id).ToHashSet(),
            [TaskActs.Follow] = stakes.Where(stake => !onlyFromBelow.Contains(stake.Id)).Select(stake => stake.Id).ToHashSet(),
            [TaskActs.StopFollowing] = await IdsOfAsync(listed.Where(task => task.Followers.Any(follower => follower.PersonId == callerId)), cancellationToken),
            [TaskActs.AddToProject] = scope.CanWorkOnProjects ? await IdsOfAsync(listed.Where(scope.TasksThroughProjects), cancellationToken) : new HashSet<long>(),
            [TaskActs.SaveAsTemplate] = await FindOnWorkedProjectsAsync(scope, listed, cancellationToken),
            [TaskActs.Delete] = await deletionRights.FindDeletableAsync(stakes.Select(stake => new RequestedTask(stake.Id, stake.RequesterId, stake.AssigningTeamId)).ToList(), cancellationToken),
        };
    }

    /// <summary>The ids of the <paramref name="listed" /> tasks that a project lists whose team's projects the caller works on.</summary>
    private async Task<IReadOnlySet<long>> FindOnWorkedProjectsAsync(ReadScope scope, IQueryable<TaskItem> listed, CancellationToken cancellationToken)
    {
        if (!scope.CanWorkOnProjects)
            return new HashSet<long>();

        IQueryable<Project> readable = db.Projects.Where(scope.Projects);
        var listings = await (from listing in db.TaskListings(listed) join project in readable on listing.ProjectId equals project.Id select new { listing.TaskId, project.TeamId })
            .Distinct().ToListAsync(cancellationToken);
        IReadOnlySet<long> worked = await projects.WorkedAmongAsync(listings.Select(listing => listing.TeamId).Distinct(), cancellationToken);
        return listings.Where(listing => worked.Contains(listing.TeamId)).Select(listing => listing.TaskId).ToHashSet();
    }

    private static async Task<HashSet<long>> IdsOfAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken) => (await tasks.Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();

    /// <summary>The tasks of a list, with what of each decides the caller's rights.</summary>
    private sealed record ListedTasks(IQueryable<TaskItem> Tasks, IReadOnlyList<RowStake> Stakes);
}
