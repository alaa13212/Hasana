using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class DeliverableKindQueryExtensions
{
    /// <summary>The kinds that count for their teams, without the replaced ones.</summary>
    public static IQueryable<DeliverableKind> Current(this IQueryable<DeliverableKind> kinds) => kinds.Where(kind => !kind.IsReplaced);

    /// <summary>
    ///     By the id of each built-in kind that <paramref name="expected" /> have, the id of the one that counts in its place in the team with <paramref name="teamId" />, or in the kind's own team
    ///     when that is not above it.
    /// </summary>
    public static async Task<IReadOnlyDictionary<long, long>> ReadCountingKindIdsAsync(this HasanaDbContext db, IEnumerable<ExpectedDeliverableBase> expected, long teamId, CancellationToken cancellationToken)
    {
        long[] kindIds = expected.Select(item => item.KindId).OfType<long>().Distinct().ToArray();
        List<DeliverableKind> named = kindIds.Length == 0 ? [] : await db.DeliverableKinds.AsNoTracking().Where(kind => kindIds.Contains(kind.Id) && kind.IsBuiltIn).ToListAsync(cancellationToken);
        if (named.Count == 0)
            return new Dictionary<long, long>();

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        Dictionary<DeliverableKind, long[]> chains = named.ToDictionary(kind => kind, kind => tree.SelfAndAbove(tree.IsSameOrBelow(teamId, kind.TeamId) ? teamId : kind.TeamId));
        long[] teamIds = chains.Values.SelectMany(chain => chain).Distinct().ToArray();
        List<DeliverableKind> current = await db.DeliverableKinds.Current().AsNoTracking().Where(kind => kind.IsBuiltIn && teamIds.Contains(kind.TeamId)).ToListAsync(cancellationToken);
        return chains.ToDictionary(
            chain => chain.Key.Id,
            chain => current.Where(kind => chain.Value.Contains(kind.TeamId)).ToList().WithoutShadowed(tree).IdStandingFor(chain.Key) ?? chain.Key.Id);
    }
}
