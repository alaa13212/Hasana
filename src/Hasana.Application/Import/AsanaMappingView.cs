namespace Hasana.Application.Import;

/// <summary>
///     The mapping as its page shows it to the caller: the first rows of the crawled projects, of which there are <paramref name="ProjectCount" />, the Asana teams still without a
///     Hasana team, and the first rows of the People table, of which there are <paramref name="UserCount" />.
/// </summary>
public sealed record AsanaMappingView(IReadOnlyList<ProjectMappingRow> Projects, int ProjectCount, IReadOnlyList<UnmatchedAsanaTeam> UnmatchedTeams, IReadOnlyList<AsanaUserRow> Users, int UserCount)
{
    /// <summary>Whether the import was closed, which leaves the mapping read only.</summary>
    public bool IsClosed { get; init; }

    /// <summary>The first rows of the crawled projects, of which there are <paramref name="projectCount" />, without the teams and people a workspace admin sees.</summary>
    public static AsanaMappingView From(IReadOnlyList<ProjectMappingRow> projects, int projectCount) => new(projects, projectCount, [], [], 0);
}
