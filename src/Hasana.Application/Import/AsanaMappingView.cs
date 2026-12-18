namespace Hasana.Application.Import;

/// <summary>The mapping as its page shows it to the caller: one row for each crawled project, the Asana teams still without a Hasana team, and the People table.</summary>
public sealed record AsanaMappingView(IReadOnlyList<ProjectMappingRow> Projects, IReadOnlyList<UnmatchedAsanaTeam> UnmatchedTeams, IReadOnlyList<AsanaUserRow> Users);
