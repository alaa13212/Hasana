using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class HandOffQueryExtensions
{
    /// <summary>The hand-offs of the task with <paramref name="taskId" />.</summary>
    public static Task<List<HandOff>> ReadHandOffsAsync(this HasanaDbContext db, long taskId, CancellationToken cancellationToken) =>
        db.HandOffs.AsNoTracking().Where(handOff => handOff.TaskId == taskId).ToListAsync(cancellationToken);
}
