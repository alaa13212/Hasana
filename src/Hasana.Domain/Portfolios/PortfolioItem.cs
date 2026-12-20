using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Portfolios;

/// <summary>A project listed in a portfolio, the portfolio listing it in the order its items were added.</summary>
[Index(nameof(PortfolioId), nameof(ProjectId), IsUnique = true)]
[Index(nameof(ProjectId))]
public sealed class PortfolioItem
{
    public long Id { get; set; }

    public long PortfolioId { get; set; }

    public long ProjectId { get; set; }

    public Portfolio Portfolio { get; set; } = null!;

    public Project Project { get; set; } = null!;
}
