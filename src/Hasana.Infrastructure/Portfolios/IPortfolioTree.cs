using Hasana.Application.Portfolios;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Portfolios nested in portfolios at any depth.</summary>
internal interface IPortfolioTree
{
    /// <summary>
    ///     Whether listing the portfolio with <paramref name="nestedPortfolioId" /> in the one with <paramref name="portfolioId" /> would make a cycle: a portfolio
    ///     listing itself, directly or at any depth.
    /// </summary>
    Task<bool> WouldCycleAsync(long portfolioId, long nestedPortfolioId, CancellationToken cancellationToken);

    /// <summary>The projects, private ones too, that the portfolio with <paramref name="portfolioId" /> or one nested below it at any depth lists, each once.</summary>
    IQueryable<Project> ProjectsUnder(long portfolioId);

    /// <summary>
    ///     The projects the caller may read that the portfolio with <paramref name="portfolioId" /> lists, or that a portfolio the caller may read nested below it
    ///     at any depth lists, each once; the caller may read that portfolio.
    /// </summary>
    Task<IQueryable<Project>> ReadReadableProjectsUnderAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     The portfolios the caller may read that the portfolio with <paramref name="portfolioId" /> lists, each with the
    ///     rollup of the projects <see cref="ReadReadableProjectsUnderAsync" /> gives for it.
    /// </summary>
    Task<IReadOnlyList<NestedPortfolioReadout>> ReadNestedAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     The rollup of the projects <see cref="ReadReadableProjectsUnderAsync" /> gives for each of <paramref name="portfolioIds" />, which the caller may read, by its
    ///     portfolio's id.
    /// </summary>
    Task<IReadOnlyDictionary<long, PortfolioRollup>> ReadRollupsAsync(IReadOnlyCollection<long> portfolioIds, CancellationToken cancellationToken);
}
