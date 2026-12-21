namespace Hasana.Application.Portfolios;

/// <summary>Where a portfolio's page lives.</summary>
public static class PortfolioLink
{
    /// <summary>The path of the portfolios list, which a portfolio's page extends with its id.</summary>
    public const string ROOT = "/portfolios";

    /// <summary>The query naming the portfolio a nested portfolio's page was opened from, which its back arrow leads to.</summary>
    public const string FROM_QUERY = "from";

    /// <summary>The path of a portfolio's page.</summary>
    public static string PathOf(long portfolioId) => $"{ROOT}/{portfolioId}";

    /// <summary>The path of the page of a portfolio nested in the one with <paramref name="parentId" />, opened from that one's page.</summary>
    public static string NestedPathOf(long portfolioId, long parentId) => $"{PathOf(portfolioId)}?{FROM_QUERY}={parentId}";
}
