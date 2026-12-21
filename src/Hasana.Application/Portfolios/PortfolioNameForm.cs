using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Portfolios;

/// <summary>What renaming a portfolio asks.</summary>
public sealed class PortfolioNameForm
{
    public long PortfolioId { get; set; }

    [ValidDisplayName(Refusal.MissingPortfolioName)]
    public string Name { get; set; } = string.Empty;
}
