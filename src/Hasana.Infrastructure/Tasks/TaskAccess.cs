using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskAccess(HasanaDbContext db, IVisibility visibility) : ITaskAccess
{
    public async Task<TaskItem> RequireReadAsync(long taskId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Tasks.Include(task => task.Project).Where(scope.Tasks).SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTask);
    }
}
