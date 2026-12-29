using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>Every team in the workspace, ordered by name, whether the person asking may create a team at the top of the tree, and where memberships come from.</summary>
public sealed record TeamList(bool CanCreateTopTeam, IReadOnlyList<TeamSummary> Teams, TeamSource Source)
{
    /// <summary>The teams that take work.</summary>
    public IReadOnlyList<TeamSummary> ListInUse() => Teams.Where(team => !team.IsRetired).ToList();

    /// <summary>The teams that take work and whose projects the person asking works on.</summary>
    public IReadOnlyList<TeamSummary> ListWorked() => ListInUse().Where(team => team.Rights.Has(TeamRight.WorkOnProjects)).ToList();

    /// <summary>The list with <paramref name="team" /> among the others by its name.</summary>
    public TeamList With(TeamSummary team) => this with { Teams = Teams.Append(team).OrderBy(other => other.Name, StringComparer.CurrentCultureIgnoreCase).ToList() };

    /// <summary>The list with a team placed under another parent.</summary>
    public TeamList With(MoveTeamForm move) => this with { Teams = Teams.Select(team => team.Id == move.TeamId ? team.Under(move.ParentId) : team).ToList() };
}
