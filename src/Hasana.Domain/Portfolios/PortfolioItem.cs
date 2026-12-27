using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Portfolios;

/// <summary>A project or a nested portfolio listed in a portfolio, the portfolio listing its items by <see cref="Position" />, then in the order they were added.</summary>
[Index(nameof(PortfolioId), nameof(ProjectId), IsUnique = true)]
[Index(nameof(PortfolioId), nameof(NestedPortfolioId), IsUnique = true)]
[Index(nameof(ProjectId))]
[Index(nameof(NestedPortfolioId))]
public sealed class PortfolioItem : IPositioned
{
    public long Id { get; set; }

    /// <summary>The id of the portfolio that lists the item.</summary>
    public long PortfolioId { get; set; }

    /// <summary>The id of the project listed; null when the item is a nested portfolio.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio listed inside <see cref="Portfolio" />; null when the item is a project.</summary>
    public long? NestedPortfolioId { get; set; }

    /// <summary>The item's place in the portfolio; the last place until the portfolio's items are put in order.</summary>
    public int Position { get; set; } = int.MaxValue;

    public Portfolio Portfolio { get; set; } = null!;

    public Project? Project { get; set; }

    public Portfolio? NestedPortfolio { get; set; }

    /// <summary>The values the portfolio gives the item for its Portfolio fields.</summary>
    public List<PortfolioFieldValue> Values { get; set; } = new();
}
