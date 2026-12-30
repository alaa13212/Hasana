using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>A portfolio's page: its owner and visibility, the caller's rights, the nested portfolios and projects the caller may read, how many items are hidden, and its table's columns and Portfolio fields in the order shown.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change the portfolio.</param>
/// <param name="CanDelete">Whether the caller leads the owning team or a team above it, or is a workspace admin.</param>
public sealed record PortfolioDetail(
    long Id,
    string Name,
    ItemVisibility Visibility,
    long TeamId,
    string TeamName,
    bool CanEdit,
    bool CanDelete,
    IReadOnlyList<PersonSummary> Members,
    IReadOnlyList<NestedPortfolioRow> Portfolios,
    IReadOnlyList<PortfolioProjectRow> Projects,
    int HiddenItemCount,
    IReadOnlyList<PortfolioColumn> Columns,
    IReadOnlyList<PortfolioFieldSummary> Fields)
{
    /// <summary>The goals the portfolio is connected to that the caller may read, the period that ends first leading, then by name.</summary>
    public IReadOnlyList<GoalRow> Goals { get; init; } = [];

    /// <summary>The id of the Dropdown field the items are grouped by when the portfolio opens; null for no grouping.</summary>
    public long? GroupFieldId { get; init; }

    /// <summary>What the projects under the portfolio that the caller may read sum up to.</summary>
    public PortfolioRollup Rollup { get; init; } = PortfolioRollup.None;

    /// <summary>The page of <paramref name="portfolio" />, whose team is loaded, with what <paramref name="readout" /> holds.</summary>
    public static PortfolioDetail From(Portfolio portfolio, PortfolioReadout readout) =>
        new(portfolio.Id, portfolio.Name, portfolio.Visibility, portfolio.TeamId, portfolio.Team.Name, readout.CanEdit, readout.CanDelete, readout.Members,
            readout.Portfolios, readout.Projects, readout.HiddenItemCount,
            portfolio.Columns, readout.Fields)
        {
            Goals = readout.Goals,
            GroupFieldId = portfolio.GroupFieldId,
            Rollup = readout.Rollup,
        };

    /// <summary>The page once <paramref name="edit" /> is made to one of its projects.</summary>
    public PortfolioDetail With(ProjectEditBase edit)
    {
        if (Projects.FirstOrDefault(row => row.ProjectId == edit.ProjectId) is not { } before)
            return this;

        PortfolioProjectRow after = before.With(edit);
        return this with { Projects = Projects.Select(row => row == before ? after : row).ToList(), Rollup = Rollup.WithChange(before.Headline, after.Headline) };
    }

    /// <summary>The page with another visibility.</summary>
    public PortfolioDetail With(ItemVisibility visibility) => this with { Visibility = visibility };

    /// <summary>The page with <paramref name="fields" /> as its Portfolio fields.</summary>
    public PortfolioDetail With(IReadOnlyList<PortfolioFieldSummary> fields) => this with { Fields = fields };

    /// <summary>The page with <paramref name="project" /> just added to it, last.</summary>
    public PortfolioDetail With(ProjectSummary project) =>
        Projects.Any(row => row.ProjectId == project.Id) ? this : this with { Projects = [.. Projects, PortfolioProjectRow.FromAdded(project)] };

    /// <summary>The page with <paramref name="portfolio" /> just nested in it, last.</summary>
    public PortfolioDetail With(PortfolioSummary portfolio) =>
        Portfolios.Any(row => row.PortfolioId == portfolio.Id) ? this : this with { Portfolios = [.. Portfolios, NestedPortfolioRow.FromAdded(portfolio)] };

    /// <summary>The page without the item listed by <paramref name="itemId" />.</summary>
    public PortfolioDetail Without(long itemId) => this with
    {
        Portfolios = Portfolios.Where(row => row.ItemId != itemId).ToList(),
        Projects = Projects.Where(row => row.ItemId != itemId).ToList(),
    };

    /// <summary>The page of the portfolio renamed to <paramref name="name" />.</summary>
    public PortfolioDetail Renamed(string name) => this with { Name = name };

    /// <summary>The page with a nested portfolio or project moved as <paramref name="move" /> asks.</summary>
    public PortfolioDetail With(MovePortfolioItemForm move) => this with
    {
        Portfolios = Moved(Portfolios, move),
        Projects = Moved(Projects, move),
    };

    /// <summary>The page once <paramref name="form" /> sets a Portfolio field on one of its items.</summary>
    public PortfolioDetail With(PortfolioFieldValueForm form) => this with
    {
        Portfolios = Portfolios.Select(row => row.ItemId == form.ItemId ? row.With(form) : row).ToList(),
        Projects = Projects.Select(row => row.ItemId == form.ItemId ? row.With(form) : row).ToList(),
    };

    /// <summary>The page with a column of its table shown or hidden as <paramref name="form" /> asks.</summary>
    public PortfolioDetail With(PortfolioColumnForm form)
    {
        IEnumerable<PortfolioColumn> others = Columns.Where(column => column != form.Column);
        return this with { Columns = (form.IsShown ? others.Append(form.Column) : others).Order().ToList() };
    }

    /// <summary>The page once <paramref name="form" /> saves the grouping it opens with.</summary>
    public PortfolioDetail With(PortfolioGroupingForm form) => this with { GroupFieldId = form.FieldId };

    private static IReadOnlyList<TRow> Moved<TRow>(IReadOnlyList<TRow> rows, MovePortfolioItemForm move) where TRow : class, IPortfolioRow
    {
        if (rows.FirstOrDefault(row => row.ItemId == move.ItemId) is not { } moved)
            return rows;

        List<TRow> others = rows.Where(row => row != moved).ToList();
        int place = others.FindIndex(row => row.ItemId == move.BeforeItemId);
        others.Insert(place < 0 ? others.Count : place, moved);
        return others;
    }
}

/// <summary>
///     What a portfolio's page adds to the portfolio: the caller's rights on it, its Portfolio members, the rows of the nested portfolios and projects the caller
///     may read, how many items the caller may not read, its Portfolio fields, the goals it is connected to that the caller may read and its rollup.
/// </summary>
public sealed record PortfolioReadout(
    bool CanEdit,
    bool CanDelete,
    IReadOnlyList<PersonSummary> Members,
    IReadOnlyList<NestedPortfolioRow> Portfolios,
    IReadOnlyList<PortfolioProjectRow> Projects,
    int HiddenItemCount,
    IReadOnlyList<PortfolioFieldSummary> Fields,
    IReadOnlyList<GoalRow> Goals,
    PortfolioRollup Rollup);
