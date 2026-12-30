using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Portfolios;

/// <summary>A named collection of projects and other portfolios owned by one team, which grants nothing on what it lists.</summary>
[Index(nameof(TeamId))]
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class Portfolio : INamed, IImported, ISearchable
{
    private static readonly PortfolioColumn[] DEFAULT_COLUMNS =
        [PortfolioColumn.OwningTeam, PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LateTasks, PortfolioColumn.LastStatusUpdate];

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Who may read the portfolio.</summary>
    public ItemVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the portfolio.</summary>
    public long TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The columns the portfolio's table shows, in the order of <see cref="PortfolioColumn" />.</summary>
    public PortfolioColumn[] Columns { get; private set; } = DEFAULT_COLUMNS;

    /// <summary>The id of the Dropdown Portfolio field the items are grouped by when the portfolio opens; null for no grouping.</summary>
    public long? GroupFieldId { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public long? ImportLoadId { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    public Team Team { get; set; } = null!;

    public ImportLoad? ImportLoad { get; set; }

    /// <summary>The people added to the portfolio, who may read it.</summary>
    public List<PortfolioMember> Members { get; set; } = new();

    /// <summary>What the portfolio lists: projects and nested portfolios.</summary>
    public List<PortfolioItem> Items { get; set; } = new();

    /// <summary>The items listing this portfolio inside other portfolios.</summary>
    public List<PortfolioItem> Listings { get; set; } = new();

    /// <summary>The Portfolio fields, whose values the portfolio gives its items.</summary>
    public List<PortfolioField> Fields { get; set; } = new();

    /// <summary>Shows <paramref name="column" /> in the portfolio's table, or hides it when not <paramref name="isShown" />.</summary>
    public void SetColumnShown(PortfolioColumn column, bool isShown)
    {
        IEnumerable<PortfolioColumn> others = Columns.Where(shown => shown != column);
        Columns = (isShown ? others.Append(column) : others).Order().ToArray();
    }

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);
}
