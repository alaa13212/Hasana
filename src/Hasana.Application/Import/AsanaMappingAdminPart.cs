namespace Hasana.Application.Import;

/// <summary>What only a workspace admin sees of the mapping: the Asana teams still without a Hasana team, and the first rows of the People table, of which there are <paramref name="UserCount" />.</summary>
public readonly record struct AsanaMappingAdminPart(IReadOnlyList<UnmatchedAsanaTeam> UnmatchedTeams, IReadOnlyList<AsanaUserRow> Users, int UserCount)
{
    /// <summary>What a caller who is not a workspace admin sees: nothing.</summary>
    public static readonly AsanaMappingAdminPart HIDDEN = new([], [], 0) { Portfolios = [] };

    /// <summary>The first rows of the crawled portfolios, of which there are <see cref="PortfolioCount" />, those archived in Asana left out.</summary>
    public required IReadOnlyList<PortfolioMappingRow> Portfolios { get; init; }

    public int PortfolioCount { get; init; }
}
