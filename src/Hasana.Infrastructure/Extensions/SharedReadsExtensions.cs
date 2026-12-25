using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class SharedReadsExtensions
{
    /// <summary>The workspace's team tree, read once for the steps that share <paramref name="reads" />.</summary>
    public static Task<TeamTree> ReadTeamTreeAsync(this ISharedReads reads, HasanaDbContext db, CancellationToken cancellationToken) =>
        reads.OnceAsync(nameof(TeamTree), () => db.ReadTeamTreeAsync(cancellationToken));
}
