using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for the deliverable kinds a team and the teams above it hold.</summary>
public static class DeliverableKindExtensions
{
    /// <summary>
    ///     <paramref name="kinds" /> with, of the built-in ones of each sort, only the one that counts for each lowest team among them: the
    ///     nearest that a team set itself, going up from that team, else its own.
    /// </summary>
    public static IReadOnlyList<DeliverableKind> WithoutShadowed(this IReadOnlyList<DeliverableKind> kinds, TeamTree tree)
    {
        HashSet<DeliverableKind> counting = kinds.Where(kind => kind.IsBuiltIn).GroupBy(kind => kind.Carries).SelectMany(sort => CountingAmong(sort.ToList(), tree)).ToHashSet();
        return kinds.Where(kind => !kind.IsBuiltIn || counting.Contains(kind)).ToList();
    }

    /// <summary>The id of the one among <paramref name="kinds" /> that is <paramref name="kind" />, or that counts in its place as a built-in kind of the same sort; null for none.</summary>
    public static long? IdStandingFor(this IReadOnlyList<DeliverableKind> kinds, DeliverableKind? kind)
    {
        if (kind is null)
            return null;

        DeliverableKind? standing = kinds.FirstOrDefault(other => other.Id == kind.Id)
                                    ?? kinds.FirstOrDefault(other => kind.IsBuiltIn && other.IsBuiltIn && other.Carries == kind.Carries);
        return standing?.Id;
    }

    private static IEnumerable<DeliverableKind> CountingAmong(IReadOnlyList<DeliverableKind> sort, TeamTree tree) =>
        sort.Where(kind => !sort.Any(other => other.TeamId != kind.TeamId && tree.IsSameOrBelow(other.TeamId, kind.TeamId)))
            .Select(lowest => tree.SelfAndAbove(lowest.TeamId)
                .Select(teamId => sort.FirstOrDefault(kind => kind.TeamId == teamId && kind.IsSetByTeam))
                .FirstOrDefault(kind => kind is not null) ?? lowest);
}
