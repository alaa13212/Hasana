namespace Hasana.Application.Import;

/// <summary>
///     The mapping as its page shows it to the caller: the first rows of the crawled projects, of which there are <paramref name="ProjectCount" />, the Asana teams still without a
///     Hasana team, and the first rows of the People table, of which there are <paramref name="UserCount" />.
/// </summary>
public sealed record AsanaMappingView(IReadOnlyList<ProjectMappingRow> Projects, int ProjectCount, IReadOnlyList<UnmatchedAsanaTeam> UnmatchedTeams, IReadOnlyList<AsanaUserRow> Users, int UserCount)
{
    /// <summary>Whether the import was closed, which leaves the mapping read only.</summary>
    public bool IsClosed { get; init; }

    /// <summary>The mapping of <paramref name="projects" /> with what the caller sees of <paramref name="people" />.</summary>
    public static AsanaMappingView From(AsanaMappingProjects projects, AsanaMappingPeople people) =>
        new(projects.Rows, projects.Count, people.UnmatchedTeams, people.Users, people.UserCount) { IsClosed = projects.IsClosed };
}
