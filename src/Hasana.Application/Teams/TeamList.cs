namespace Hasana.Application.Teams;

/// <summary>Every team in the workspace, ordered by name, and whether the person asking may create a team at the top of the tree.</summary>
public sealed record TeamList(bool CanCreateTopTeam, IReadOnlyList<TeamSummary> Teams);
