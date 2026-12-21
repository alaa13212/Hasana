using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Portfolios;

/// <summary>A person added to a portfolio, who may read it whatever its visibility but not change it, and reads none of its projects by that alone.</summary>
[PrimaryKey(nameof(PortfolioId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class PortfolioMember
{
    public long PortfolioId { get; set; }

    public long PersonId { get; set; }

    public Portfolio Portfolio { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
