using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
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
        List<long> workableTeams = [];
        foreach (long teamId in await tasks.Select(task => task.Project.TeamId).Distinct().ToListAsync(cancellationToken))
        {
            if (await projects.CanWorkAsync(teamId, cancellationToken))
                workableTeams.Add(teamId);
        }

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> held = db.Tasks.Where(scope.HeldTasks);
        return (await tasks.Where(task => workableTeams.Contains(task.Project.TeamId) || held.Any(mine => mine.Id == task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<IReadOnlySet<long>> FindLinkableAsync(TaskItem task, IReadOnlyList<long> otherIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks).Where(other => otherIds.Contains(other.Id));
        return await CanChangeAsync(task, cancellationToken) ? (await readable.Select(other => other.Id).ToListAsync(cancellationToken)).ToHashSet() : await FindChangeableAsync(readable, cancellationToken);
    }
}
