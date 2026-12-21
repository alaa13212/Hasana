using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Portfolios;

namespace Hasana.Application.Portfolios;

/// <summary>What showing or hiding one column of a portfolio's table asks.</summary>
public sealed class PortfolioColumnForm
{
    public long PortfolioId { get; set; }

    [DefinedValue(Refusal.UnknownPortfolioColumn)]
    public PortfolioColumn Column { get; set; }

    /// <summary>Whether the table is to show the column.</summary>
    public bool IsShown { get; set; }
}
