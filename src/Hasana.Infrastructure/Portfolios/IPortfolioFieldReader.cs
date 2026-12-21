using Hasana.Application.Portfolios;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Reads the Portfolio fields of a portfolio.</summary>
internal interface IPortfolioFieldReader
{
    /// <summary>The fields of the portfolio with <paramref name="portfolioId" />, in the order shown, whoever the caller is.</summary>
    Task<IReadOnlyList<PortfolioFieldSummary>> ReadAsync(long portfolioId, CancellationToken cancellationToken);
}
