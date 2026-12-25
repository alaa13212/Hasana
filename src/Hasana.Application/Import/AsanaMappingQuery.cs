namespace Hasana.Application.Import;

/// <summary>How much of the project rows, the portfolio rows, the Goal team rows and the People table to read: the first pages of <see cref="PAGE_SIZE" /> of each.</summary>
public sealed class AsanaMappingQuery
{
    /// <summary>How many rows a page holds.</summary>
    public const int PAGE_SIZE = 50;

    /// <summary>The most pages of a list one read gives.</summary>
    public const int MAX_PAGES = 200;

    /// <summary>How many pages of project rows to read; at least 1.</summary>
    public int ProjectPages { get; set; } = 1;

    /// <summary>How many pages of portfolio rows to read; at least 1.</summary>
    public int PortfolioPages { get; set; } = 1;

    /// <summary>How many pages of Goal team rows to read; at least 1.</summary>
    public int GoalTeamPages { get; set; } = 1;

    /// <summary>How many pages of the People table to read; at least 1.</summary>
    public int UserPages { get; set; } = 1;
}
