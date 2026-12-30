namespace Hasana.Application.Import;

/// <summary>
///     The mapping as its page shows it to the caller: the first rows of the crawled projects, of which there are <paramref name="ProjectCount" />, the Asana teams still without a
///     Hasana team, and the first rows of the People table, of which there are <paramref name="UserCount" />.
/// </summary>
public sealed record AsanaMappingView(IReadOnlyList<ProjectMappingRow> Projects, int ProjectCount, IReadOnlyList<UnmatchedAsanaTeam> UnmatchedTeams, IReadOnlyList<AsanaUserRow> Users, int UserCount)
{
    /// <summary>The first rows of the crawled portfolios, of which there are <see cref="PortfolioCount" />; none for a caller who is not a workspace admin.</summary>
    public IReadOnlyList<PortfolioMappingRow> Portfolios { get; init; } = [];

    public int PortfolioCount { get; init; }

    /// <summary>The first Goal team rows, of which there are <see cref="GoalTeamCount" />; none for a caller who is not a workspace admin.</summary>
    public IReadOnlyList<GoalTeamMappingRow> GoalTeams { get; init; } = [];

    public int GoalTeamCount { get; init; }

    /// <summary>Whether the import was closed, which leaves the mapping read only.</summary>
    public bool IsClosed { get; init; }

    /// <summary>How many of the caller's Project rows, those not read yet among them, await Sign-off.</summary>
    public int AwaitingCount { get; init; }

    /// <summary>How many of the caller's Project rows, those not read yet among them, were sent back.</summary>
    public int SentBackCount { get; init; }

    /// <summary>The mapping of <paramref name="projects" /> with what a workspace admin sees besides, <paramref name="adminPart" />.</summary>
    public static AsanaMappingView From(AsanaMappingProjects projects, AsanaMappingAdminPart adminPart) =>
        new(projects.Rows, projects.Count, adminPart.UnmatchedTeams, adminPart.Users, adminPart.UserCount)
        {
            Portfolios = adminPart.Portfolios,
            PortfolioCount = adminPart.PortfolioCount,
            GoalTeams = adminPart.GoalTeams,
            GoalTeamCount = adminPart.GoalTeamCount,
            IsClosed = projects.IsClosed,
            AwaitingCount = projects.AwaitingCount,
            SentBackCount = projects.SentBackCount,
        };
}
