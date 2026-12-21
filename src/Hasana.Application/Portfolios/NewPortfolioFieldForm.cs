using Hasana.Application.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>What creating a Portfolio field asks, with the portfolio that gets it.</summary>
public sealed class NewPortfolioFieldForm : NewFieldFormBase
{
    public long PortfolioId { get; set; }
}
