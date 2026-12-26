using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskAccess(HasanaDbContext db, IProjectAccess projects, IVisibility visibility, IChangeActor actor) : ITaskAccess
{
    public async Task RequireMayChangeDatesAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

        TeamRights teamRights = await actor.RightsInAsync(task.AssigningTeamId, cancellationToken);
        if (!task.MayChangeDates(new TaskChanger(actor.PersonId, task.IsMilestone && await CanChangeAsync(task, cancellationToken)) { IsRule = actor.Rule is not null }, teamRights))
            throw new RefusedException(Refusal.DueDateNotAllowed);
    }

    public async Task RequireMayChangeDatesOfAllAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        await RequireReadAllAsync(taskIds, cancellationToken);
        IReadOnlyList<TaskDateRights> open = await ReadDateRightsAsync(db.Tasks.Where(task => taskIds.Contains(task.Id)), null, cancellationToken);
        if (open.Count < taskIds.Count)
            throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

        if (open.Any(task => !task.CanChange))
            throw new RefusedException(Refusal.DueDateNotAllowed);
    }

    public async Task<IReadOnlyList<TaskDateRights>> ReadDateRightsAsync(IQueryable<TaskItem> tasks, long? projectId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> open = tasks.Where(task => task.ClosedAt == null);
        IQueryable<TaskItem> waiting = db.Tasks.Where(TaskItem.IS_IN_INTAKE);
        List<OwnedTask> owned = await open.Select(task => new OwnedTask(
            new OpenTask(task.Id, new TaskDateStanding(task.AssigneeId, false, task.IsMilestone, waiting.Any(item => item.Id == task.Id), task.DueDate != null),
                task.AssigneeTeamId ?? task.Project.TeamId, task.AssigneeTeam != null ? task.AssigneeTeam.Name : task.ProjectId == projectId ? task.Project.Team.Name : null,
                projectId != null && task.ProjectId != projectId)
            { RequestedDate = task.RequestedDate, RequesterId = task.RequesterId, HasRepeat = task.Repeat != null },
            task.Project.TeamId)).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, TeamRights> teamRights = await actor.RightsInEachAsync(owned.SelectMany(task => new[] { task.Task.TeamId, task.OwningTeamId }), cancellationToken);
        IReadOnlySet<long> changeable = owned.Exists(task => task.Task.Standing.IsMilestone)
            ? await FindChangeableAsync(open.Where(task => task.IsMilestone), teamRights, cancellationToken)
            : new HashSet<long>();
        return owned.Select(task => TaskDateRights.From(task.Task, new TaskDateReadout(new TaskChanger(actor.PersonId, changeable.Contains(task.Task.Id)) { IsRule = actor.Rule is not null }, teamRights[task.Task.TeamId]))).ToList();
    }

    public async Task<TaskItem> RequireReadAsync(long taskId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> named = db.Tasks.Include(task => task.Project).Where(task => task.Id == taskId);
        return await named.Where(scope.TasksAtHand).SingleOrDefaultAsync(cancellationToken)
               ?? await named.Where(scope.Tasks).SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTask);
    }

    public async Task RequireReadAllAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (await db.Tasks.Where(scope.Tasks).CountAsync(task => taskIds.Contains(task.Id), cancellationToken) != taskIds.Count)
            throw new RefusedException(Refusal.UnknownTask);
    }

    public async Task<TaskItem> FindForChangeAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await RequireReadAsync(taskId, cancellationToken);
        return await CanChangeAsync(task, cancellationToken) ? task : throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    public async Task<bool> CanChangeAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (await projects.CanWorkAsync(task.Project.TeamId, cancellationToken))
            return true;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Tasks.Where(scope.HeldTasks).AnyAsync(held => held.Id == task.Id, cancellationToken);
    }

    public async Task<IReadOnlySet<long>> FindChangeableAsync(IQueryable<TaskItem> tasks, CancellationToken cancellationToken)
    {
        List<long> owningTeams = await tasks.Select(task => task.Project.TeamId).Distinct().ToListAsync(cancellationToken);
        return await FindChangeableAsync(tasks, await actor.RightsInEachAsync(owningTeams, cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyList<TaskPair>> FindLinkableAsync(IReadOnlyCollection<TaskPair> pairs, CancellationToken cancellationToken)
    {
        long[] involved = pairs.SelectMany(pair => new[] { pair.TaskId, pair.OtherId }).Distinct().ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks).Where(task => involved.Contains(task.Id));
        HashSet<long> readableIds = (await readable.Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        IReadOnlySet<long> changeable = await FindChangeableAsync(readable, cancellationToken);
        return pairs.Where(pair => readableIds.Contains(pair.TaskId) && readableIds.Contains(pair.OtherId) && (changeable.Contains(pair.TaskId) || changeable.Contains(pair.OtherId))).ToList();
    }

    /// <summary>The ids of the <paramref name="tasks" /> the caller, who has <paramref name="teamRights" /> in the teams that own them, may change.</summary>
    private async Task<IReadOnlySet<long>> FindChangeableAsync(IQueryable<TaskItem> tasks, IReadOnlyDictionary<long, TeamRights> teamRights, CancellationToken cancellationToken)
    {
        long[] workableTeams = teamRights.Where(team => team.Value.Has(TeamRight.WorkOnProjects)).Select(team => team.Key).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> held = db.Tasks.Where(scope.HeldTasks);
        return (await tasks.Where(task => workableTeams.Contains(task.Project.TeamId) || held.Any(mine => mine.Id == task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>An open task, and the team whose project owns it.</summary>
    private sealed record OwnedTask(OpenTask Task, long OwningTeamId);
}
