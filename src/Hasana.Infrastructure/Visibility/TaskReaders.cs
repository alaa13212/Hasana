using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class TaskReaders(HasanaDbContext db, IVisibility visibility) : ITaskReaders
{
    /// <summary>What everybody in the workspace may read, whatever their teams.</summary>
    private static readonly ReadScope ANYBODY = new(ReadScope.NOBODY_ID, new ReadReach(false, false, [], []));

    public async Task<IReadOnlySet<long>> FindOutsidersAsync(long[] personIds, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (personIds.Length == 0 || await task.AnyAsync(ANYBODY.Tasks, cancellationToken))
            return new HashSet<long>();

        IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(personIds, cancellationToken);
        List<long> readers = await scopes.Select(scope => task.Where(scope.Tasks).Select(_ => scope.PersonId)).Aggregate(Queryable.Concat).ToListAsync(cancellationToken);
        return personIds.Except(readers).ToHashSet();
    }
}
