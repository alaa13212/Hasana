using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class HandOffQueryExtensions
{
    /// <summary>The hand-offs of the task with <paramref name="taskId" />.</summary>
    public static Task<List<HandOff>> ReadHandOffsAsync(this HasanaDbContext db, long taskId, CancellationToken cancellationToken) =>
        db.HandOffsOf([taskId]).ToListAsync(cancellationToken);

    /// <summary>The hand-offs of the tasks with <paramref name="taskIds" />, untracked.</summary>
    public static IQueryable<HandOff> HandOffsOf(this HasanaDbContext db, IReadOnlyCollection<long> taskIds) => db.HandOffs.AsNoTracking().Where(handOff => taskIds.Contains(handOff.TaskId));
}
