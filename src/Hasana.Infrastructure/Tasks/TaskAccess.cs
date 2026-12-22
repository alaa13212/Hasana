using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskAccess(HasanaDbContext db, IProjectAccess projects, IVisibility visibility, ITeamRights rights, ICurrentSession session) : ITaskAccess
{
    public async Task RequireMayChangeDatesAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

        long callerId = session.RequirePersonId();
        TeamRights teamRights = await rights.GetAsync(callerId, task.AssigningTeamId, cancellationToken);
        if (!task.MayChangeDates(new TaskChanger(callerId, task.IsMilestone && await CanChangeAsync(task, cancellationToken)), teamRights))
            throw new RefusedException(Refusal.DueDateNotAllowed);
    }

    public async Task<IReadOnlyList<TaskDateRights>> ReadDateRightsAsync(IQueryable<TaskItem> tasks, long? projectId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> open = tasks.Where(task => task.DueDate != null && task.ClosedAt == null);
        IQueryable<TaskItem> waiting = db.Tasks.Where(TaskItem.IS_IN_INTAKE);
        List<OwnedTask> dated = await open.Select(task => new OwnedTask(
            new DatedTask(task.Id, new TaskDateStanding(task.AssigneeId, false, task.IsMilestone, waiting.Any(item => item.Id == task.Id), true),
                task.AssigneeTeamId ?? task.Project.TeamId, task.AssigneeTeam != null ? task.AssigneeTeam.Name : task.ProjectId == projectId ? task.Project.Team.Name : null),
            task.Project.TeamId)).ToListAsync(cancellationToken);
        long callerId = session.RequirePersonId();
        IReadOnlyDictionary<long, TeamRights> teamRights = await rights.GetEachAsync(callerId, dated.SelectMany(task => new[] { task.Dated.TeamId, task.OwningTeamId }), cancellationToken);
        IReadOnlySet<long> changeable = dated.Exists(task => task.Dated.Standing.IsMilestone)
            ? await FindChangeableAsync(open.Where(task => task.IsMilestone), teamRights, cancellationToken)
            : new HashSet<long>();
        return dated.Select(task => TaskDateRights.From(task.Dated, new TaskDateReadout(new TaskChanger(callerId, changeable.Contains(task.Dated.Id)), teamRights[task.Dated.TeamId]))).ToList();
    }

    public async Task<TaskItem> RequireReadAsync(long taskId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Tasks.Include(task => task.Project).Where(scope.Tasks).SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTask);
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
        return await FindChangeableAsync(tasks, await rights.GetEachAsync(session.RequirePersonId(), owningTeams, cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlySet<long>> FindLinkableAsync(TaskItem task, IReadOnlyList<long> otherIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks).Where(other => otherIds.Contains(other.Id));
        return await CanChangeAsync(task, cancellationToken) ? (await readable.Select(other => other.Id).ToListAsync(cancellationToken)).ToHashSet() : await FindChangeableAsync(readable, cancellationToken);
    }

    /// <summary>The ids of the <paramref name="tasks" /> the caller, who has <paramref name="teamRights" /> in the teams that own them, may change.</summary>
    private async Task<IReadOnlySet<long>> FindChangeableAsync(IQueryable<TaskItem> tasks, IReadOnlyDictionary<long, TeamRights> teamRights, CancellationToken cancellationToken)
    {
        long[] workableTeams = teamRights.Where(team => team.Value.Has(TeamRight.WorkOnProjects)).Select(team => team.Key).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> held = db.Tasks.Where(scope.HeldTasks);
        return (await tasks.Where(task => workableTeams.Contains(task.Project.TeamId) || held.Any(mine => mine.Id == task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>A task with a Due date, and the team whose project owns it.</summary>
    private sealed record OwnedTask(DatedTask Dated, long OwningTeamId);
}
