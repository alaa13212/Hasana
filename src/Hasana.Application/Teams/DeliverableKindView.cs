using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>A deliverable kind as Team policies and the review request show it, with the team that owns it.</summary>
public sealed record DeliverableKindView(
    long Id,
    long TeamId,
    string TeamName,
    string Name,
    DeliverableCarries Carries,
    string LinkHost,
    DeliverableIcon Icon,
    bool IsOffered,
    bool IsBuiltIn)
{
    /// <summary>The view of <paramref name="kind" />, which needs its team loaded.</summary>
    public static DeliverableKindView From(DeliverableKind kind) =>
        new(kind.Id, kind.TeamId, kind.Team.Name, kind.Name, kind.Carries, kind.LinkHost, kind.Icon, kind.IsOffered, kind.IsBuiltIn);
}
