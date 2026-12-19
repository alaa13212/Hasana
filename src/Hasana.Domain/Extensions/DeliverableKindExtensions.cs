using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for the deliverable kinds a team and the teams above it hold.</summary>
public static class DeliverableKindExtensions
{
    /// <summary>
    ///     <paramref name="kinds" /> without the built-in kinds that a built-in kind of the same sort on a team below them replaces, so a
    ///     team that renamed or turned off its Link does not also offer the Link of the teams above.
    /// </summary>
    public static IReadOnlyList<DeliverableKind> WithoutShadowed(this IReadOnlyList<DeliverableKind> kinds, TeamTree tree) =>
        kinds.Where(kind => !kind.IsBuiltIn || !kinds.Any(other => other.IsBuiltIn && other.Carries == kind.Carries && other.TeamId != kind.TeamId && tree.IsSameOrBelow(other.TeamId, kind.TeamId))).ToList();
}
