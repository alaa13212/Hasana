namespace Hasana.Application.Portfolios;

/// <summary>Where a portfolio's page lives.</summary>
public static class PortfolioLink
{
    /// <summary>The path of the portfolios list, which a portfolio's page extends with its id.</summary>
    public const string ROOT = "/portfolios";

    /// <summary>The path of a portfolio's page.</summary>
    public static string PathOf(long portfolioId) => $"{ROOT}/{portfolioId}";
}
