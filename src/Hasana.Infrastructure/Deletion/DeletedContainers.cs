using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletedContainers(HasanaDbContext db) : IDeletedContainers
{
    public async Task<DeletedContainerLookup> LoadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        long[] ids = [.. taskIds];
        Dictionary<long, DeletedTaskPlace> tasks = await db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(task => task.DeletedAt != null)
            .Select(task => new DeletedTaskPlace(task.Id, task.Name, task.ParentId)).ToDictionaryAsync(place => place.Id, cancellationToken);
        Dictionary<long, string> projects = await db.Projects.IgnoreQueryFilters().AsNoTracking().Where(project => project.DeletedAt != null)
            .ToDictionaryAsync(project => project.Id, project => project.Name, cancellationToken);
        var above = await db.TaskAncestors.AsNoTracking().Where(ancestor => ids.Contains(ancestor.TaskId)).Select(ancestor => new { ancestor.TaskId, ancestor.AncestorId }).ToListAsync(cancellationToken);
        return new DeletedContainerLookup(tasks, projects, above.ToLookup(ancestor => ancestor.TaskId, ancestor => ancestor.AncestorId));
    }
}
