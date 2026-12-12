using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskAccess(HasanaDbContext db, IProjectAccess projects, IVisibility visibility) : ITaskAccess
{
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

    public async Task<TaskItem> FindInProjectsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await RequireReadAsync(taskId, cancellationToken);
        return task.ParentId is null ? task : throw new RefusedException(Refusal.UnknownTask);
    }
}
