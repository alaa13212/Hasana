using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class ProjectQueryExtensions
{
    /// <summary>The ids of the projects the person of <paramref name="scope" /> pinned to their side navigation.</summary>
    public static async Task<HashSet<long>> PinnedProjectIdsAsync(this HasanaDbContext db, ReadScope scope, CancellationToken cancellationToken) =>
        (await db.ProjectPins.Where(pin => pin.PersonId == scope.PersonId).Select(pin => pin.ProjectId).ToListAsync(cancellationToken)).ToHashSet();
}
