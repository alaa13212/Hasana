using Hasana.Application.Portfolios;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Timelines;

/// <summary>A line of a portfolio's timeline: a dated item's <c>Bar</c>, or the band that names the <c>Group</c> of the bars under it, holding only the items that have one.</summary>
public sealed record PortfolioLine(string Key, PortfolioBar? Bar, PortfolioItemGroup? Group)
{
    /// <summary>The lines of <paramref name="bars" />, those of each of <paramref name="groups" /> under its band; a group without a bar has none. Null groups leave the bars as they are.</summary>
    public static IReadOnlyList<PortfolioLine> ListOf(IReadOnlyList<PortfolioBar> bars, IReadOnlyList<PortfolioItemGroup>? groups)
    {
        if (groups is null)
            return bars.Select(Of).ToList();

        Dictionary<string, PortfolioBar> byKey = bars.ToDictionary(bar => bar.Key);
        return groups.SelectMany(LinesOf).ToList();

        IEnumerable<PortfolioLine> LinesOf(PortfolioItemGroup group)
        {
            List<NestedPortfolioRow> portfolios = group.Portfolios.Where(row => byKey.ContainsKey(PortfolioBar.KeyOf(row))).ToList();
            List<PortfolioProjectRow> projects = group.Projects.Where(row => byKey.ContainsKey(PortfolioBar.KeyOf(row))).ToList();
            if (portfolios.Count + projects.Count == 0)
                return [];

            PortfolioLine band = new($"group-{group.Key}", null, group with { Portfolios = portfolios, Projects = projects });
            return [band, .. portfolios.Select(PortfolioBar.KeyOf).Concat(projects.Select(PortfolioBar.KeyOf)).Select(key => Of(byKey[key]))];
        }
    }

    private static PortfolioLine Of(PortfolioBar bar) => new(bar.Key, bar, null);
}
