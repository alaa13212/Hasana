namespace Hasana.Application.Portfolios;

/// <summary>Where a portfolio's page lives.</summary>
public static class PortfolioLink
{
    /// <summary>The path of the portfolios list, which a portfolio's page extends with its id.</summary>
    public const string ROOT = "/portfolios";

    /// <summary>The query naming each portfolio opened on the way to a nested portfolio's page, the outermost first; its back arrow leads to the last.</summary>
    public const string FROM_QUERY = "from";

    /// <summary>The query naming the view a portfolio's page shows: <see cref="TIMELINE_VIEW" />, or the List for anything else.</summary>
    public const string VIEW_QUERY = "view";

    /// <summary>The <see cref="VIEW_QUERY" /> of the Timeline.</summary>
    public const string TIMELINE_VIEW = "timeline";

    /// <summary>The query naming what a portfolio's items are grouped by: the id of one of its Dropdown fields, or <see cref="NO_GROUP" />; without it the portfolio's saved grouping holds.</summary>
    public const string GROUP_BY_QUERY = "by";

    /// <summary>The <see cref="GROUP_BY_QUERY" /> of no grouping.</summary>
    public const string NO_GROUP = "none";

    /// <summary>The query that has a portfolio's page show completed projects too, as <see cref="EVERY_PROJECT" /> says; without it they are hidden.</summary>
    public const string SHOW_QUERY = "show";

    /// <summary>The <see cref="SHOW_QUERY" /> of completed projects too.</summary>
    public const string EVERY_PROJECT = "all";

    /// <summary>The path of a portfolio's page.</summary>
    public static string PathOf(long portfolioId) => $"{ROOT}/{portfolioId}";

    /// <summary>The path of a portfolio's page on its Timeline.</summary>
    public static string TimelinePathOf(long portfolioId) => $"{PathOf(portfolioId)}?{VIEW_QUERY}={TIMELINE_VIEW}";

    /// <summary>The path of a portfolio's page reached through the portfolios with <paramref name="openedFromIds" />, the outermost first; its own page alone when there are none.</summary>
    public static string PathWithTrailOf(long portfolioId, IReadOnlyList<long> openedFromIds) =>
        openedFromIds.Count == 0 ? PathOf(portfolioId) : $"{PathOf(portfolioId)}?{string.Join('&', openedFromIds.Select(id => $"{FROM_QUERY}={id}"))}";
}
