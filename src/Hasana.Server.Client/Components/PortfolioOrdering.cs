using Hasana.Application.Filtering;
using Hasana.Application.Portfolios;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;

namespace Hasana.Server.Client.Components;

/// <summary>What the items of a portfolio's page are in order of and whether that is reversed.</summary>
public readonly record struct PortfolioOrdering(PortfolioSort By, bool IsDescending = false)
{
    /// <summary>The portfolio's own order.</summary>
    public static readonly PortfolioOrdering NONE = new(PortfolioSort.Position);

    /// <summary>Whether the lowest, first or earliest value comes first.</summary>
    public bool IsRising => IsDescending == (By == PortfolioSort.LateTasks);

    /// <summary>The order <paramref name="text" /> of an address names; the portfolio's own for none and for text that is not a sort.</summary>
    public static PortfolioOrdering Read(string? text)
    {
        (string name, bool isDescending) = SortAddress.Split(text);
        return EnumParser.ReadDefined<PortfolioSort>(name) is { } sort and not PortfolioSort.Position ? new PortfolioOrdering(sort, isDescending) : NONE;
    }

    /// <summary>The text of an address for the order; null for the portfolio's own.</summary>
    public string? Write() => By == PortfolioSort.Position ? null : SortAddress.Write(By.ToString(), IsDescending);

    /// <summary>The order once the heading of <paramref name="column" /> is pressed: by it, then the other way round, then the portfolio's own.</summary>
    public PortfolioOrdering AfterPressing(PortfolioSort column) => By == column && IsDescending ? NONE : AfterPicking(column);

    /// <summary>The order once <paramref name="sort" /> is picked from a menu: by it, or the other way round when it is by it already.</summary>
    public PortfolioOrdering AfterPicking(PortfolioSort sort) => By == sort && sort != PortfolioSort.Position ? this with { IsDescending = !IsDescending } : new PortfolioOrdering(sort);

    /// <summary>The <paramref name="projects" /> in this order, those without a value last and equal ones as they stood.</summary>
    public IReadOnlyList<PortfolioProjectRow> Arrange(IReadOnlyList<PortfolioProjectRow> projects) => By switch
    {
        PortfolioSort.Name => Arranged(projects, row => row.Name),
        PortfolioSort.Status => Arranged(projects, row => row.Headline.Status.Value),
        PortfolioSort.Progress => Arranged(projects, ProgressOf),
        PortfolioSort.TargetFinish => Arranged(projects, row => row.Headline.TargetFinish),
        PortfolioSort.OwningTeam => Arranged(projects, row => row.TeamName),
        PortfolioSort.ProjectOwner => Arranged(projects, row => row.Facts.Owner?.Name),
        PortfolioSort.LateTasks => Arranged(projects, row => row.Facts.LateTaskCount),
        _ => projects,
    };

    /// <summary>The nested <paramref name="portfolios" /> in this order, as they stood where it is by what only a project has.</summary>
    public IReadOnlyList<NestedPortfolioRow> Arrange(IReadOnlyList<NestedPortfolioRow> portfolios) => By switch
    {
        PortfolioSort.Name => Arranged(portfolios, row => row.Name),
        PortfolioSort.TargetFinish => Arranged(portfolios, row => row.Rollup.LatestFinish),
        PortfolioSort.OwningTeam => Arranged(portfolios, row => row.TeamName),
        _ => portfolios,
    };

    private static IComparable? ProgressOf(PortfolioProjectRow row) =>
        row.Headline is { Kind: ProjectKind.Delivery, TaskCount: > 0 } headline ? (double)headline.CompletedTaskCount / headline.TaskCount : null;

    private IReadOnlyList<TRow> Arranged<TRow>(IReadOnlyList<TRow> rows, Func<TRow, IComparable?> valueOf)
    {
        IOrderedEnumerable<TRow> valued = rows.OrderBy(row => valueOf(row) is null);
        return (IsRising ? valued.ThenBy(valueOf) : valued.ThenByDescending(valueOf)).ToList();
    }
}
