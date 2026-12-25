using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>Every team in the workspace, ordered by name, whether the person asking may create a team at the top of the tree, and where memberships come from.</summary>
public sealed record TeamList(bool CanCreateTopTeam, IReadOnlyList<TeamSummary> Teams, TeamSource Source = TeamSource.Hasana)
{
    /// <summary>The teams that take work.</summary>
    public IReadOnlyList<TeamSummary> ListInUse() => Teams.Where(team => !team.IsRetired).ToList();

    /// <summary>The list of <paramref name="teams" />, in their order.</summary>
    public static TeamList From(IReadOnlyList<TeamSummary> teams, TeamListReadout readout) => new(readout.CanCreateTopTeam, teams, readout.Source);
}

/// <summary>Whether the person asking may create a team at the top of the tree, and where memberships come from.</summary>
public readonly record struct TeamListReadout(bool CanCreateTopTeam, TeamSource Source);
