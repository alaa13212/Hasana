using Hasana.Application.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Portfolios nested in portfolios at any depth, as the caller may read them.</summary>
internal interface IPortfolioTree
{
    /// <summary>
    ///     Whether listing the portfolio with <paramref name="nestedPortfolioId" /> in the one with <paramref name="portfolioId" /> would make a portfolio list
    ///     itself, directly or at any depth; keeps the changes that nest portfolios apart until the open transaction ends.
    /// </summary>
    Task<bool> WouldCircleAsync(long portfolioId, long nestedPortfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     The projects the caller may read that the portfolio with <paramref name="portfolioId" /> lists, or that a portfolio the caller may read nested below it
    ///     at any depth lists, each once; the caller may read that portfolio.
    /// </summary>
    Task<IQueryable<Project>> ReadReadableProjectsUnderAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>The rollup of the projects <see cref="ReadReadableProjectsUnderAsync" /> gives for the portfolio with <paramref name="portfolioId" />.</summary>
    Task<PortfolioRollup> RollUpAsync(long portfolioId, CancellationToken cancellationToken);
}
