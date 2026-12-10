using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>A team, its place in the team tree and what the person asking may do to it.</summary>
/// <param name="ParentId">The id of the team it sits under; null at the top of the tree.</param>
/// <param name="Rights">What the person asking may do to the team.</param>
public sealed record TeamSummary(long Id, string Name, long? ParentId, TeamRights Rights)
{
    public TeamNode ToNode() => new(Id, ParentId);
}
