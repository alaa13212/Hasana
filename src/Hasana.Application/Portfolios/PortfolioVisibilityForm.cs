using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>What changing a portfolio's visibility asks: the portfolio and who may read it from now on.</summary>
public sealed class PortfolioVisibilityForm
{
    public long PortfolioId { get; set; }

    [DefinedValue(Refusal.UnknownProjectVisibility)]
    public ProjectVisibility Visibility { get; set; }
}
