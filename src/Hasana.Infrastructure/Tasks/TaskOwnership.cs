using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskOwnership(HasanaDbContext db, IWorkChanges changes, ILiveReach reach) : ITaskOwnership
{
    public async Task<IReadOnlyList<long>> PassOnAsync(PassOn passOn, CancellationToken cancellationToken)
    {
        long[] taskIds = [.. passOn.TaskIds];
        IQueryable<TaskHome> others = db.TaskHomes.IgnoreQueryFilters().Where(home => taskIds.Contains(home.TaskId) && home.ProjectId != passOn.FromProjectId);
        if (passOn.IsDeletedProjectSkipped)
            others = others.Where(home => home.Project.DeletedAt == null);

        var homes = await others.Select(home => new { home.TaskId, home.ProjectId }).ToListAsync(cancellationToken);
        ILookup<long, long> toProject = homes.GroupBy(home => home.TaskId).ToLookup(group => group.Min(home => home.ProjectId), group => group.Key);
        foreach (IGrouping<long, long> group in toProject)
            await HandOverAsync(new HandOver(passOn.FromProjectId, group.Key, group.ToArray()), cancellationToken);

        return toProject.SelectMany(group => group).ToArray();
    }

    public async Task HandOverAsync(HandOver handOver, CancellationToken cancellationToken)
    {
        long[] roots = [.. handOver.TaskIds];
        long toProjectId = handOver.ToProjectId;
        long fromProjectId = handOver.FromProjectId;
        IQueryable<TaskItem> affected = db.Tasks.IgnoreQueryFilters().Where(task => roots.Contains(task.Id) || task.Ancestors.Any(above => roots.Contains(above.AncestorId)));
        long[] affectedIds = await affected.Select(task => task.Id).ToArrayAsync(cancellationToken);
        await changes.UpdateInBulkAsync(new BulkUpdate<TaskItem>(affected,
            setters => setters.SetProperty(task => task.ProjectId, toProjectId)
                .SetProperty(task => task.DeletedWithProjectId, task => task.DeletedWithProjectId == fromProjectId ? toProjectId : task.DeletedWithProjectId),
            reach.HandOver(handOver with { TaskIds = affectedIds })), cancellationToken);
    }
}
