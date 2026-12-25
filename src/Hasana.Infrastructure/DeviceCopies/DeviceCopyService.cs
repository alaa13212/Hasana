using Hasana.Application.DeviceCopies;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DeviceCopies;

internal sealed class DeviceCopyService(HasanaDbContext db, IVisibility visibility) : IDeviceCopyService
{
    public async Task<CopiedItems> GetReadableAsync(CopiedItems copied, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(copied);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return new CopiedItems
        {
            TaskIds = await db.Tasks.Where(scope.Tasks).Where(task => copied.TaskIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken),
            ProjectIds = await db.Projects.Where(scope.Projects).Where(project => copied.ProjectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken),
        };
    }
}
