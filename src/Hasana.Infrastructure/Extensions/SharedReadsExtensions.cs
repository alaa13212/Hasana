using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class SharedReadsExtensions
{
    /// <summary>The workspace's team tree, read once for the steps that share <paramref name="reads" />.</summary>
    public static Task<TeamTree> ReadTeamTreeAsync(this ISharedReads reads, HasanaDbContext db, CancellationToken cancellationToken) =>
        reads.OnceAsync(nameof(TeamTree), () => db.ReadTeamTreeAsync(cancellationToken));

    /// <summary>The standing of the person with <paramref name="personId" /> in the workspace, read once for the steps that share <paramref name="reads" />.</summary>
    public static Task<WorkspaceStanding> ReadStandingAsync(this ISharedReads reads, HasanaDbContext db, long personId, CancellationToken cancellationToken) =>
        reads.OnceAsync(personId, () => db.ReadStandingAsync(personId, cancellationToken));

    /// <summary>What <paramref name="read" /> answers, its steps sharing what <see cref="ISharedReads.OnceAsync{T}" /> reads.</summary>
    public static async Task<T> ReadTogetherAsync<T>(this ISharedReads reads, Func<Task<T>> read)
    {
        T answer = default!;
        await reads.ShareAsync(async () => { answer = await read(); });
        return answer;
    }
}
