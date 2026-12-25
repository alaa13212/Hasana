using Hasana.Application.Import;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>The rows of the mapping for the portfolios a finished crawl brought.</summary>
internal interface IPortfolioRows
{
    /// <summary>
    ///     Makes the rows those of the portfolios the crawl came across, with what they list, keeping the teams chosen; one Asana did not share, in itself, in what it lists or through the
    ///     portfolio that held it, keeps its row and what it listed before, marked unavailable. When Asana refused the crawl the whole list, the rows stay those of the crawl before, marked unavailable once its raw data is deleted. The caller saves.
    /// </summary>
    Task SyncAsync(CancellationToken cancellationToken);

    /// <summary>The <paramref name="portfolios" />, in their order, with the team each goes to.</summary>
    Task<IReadOnlyList<PortfolioTeam>> ReadAsync(IQueryable<AsanaPortfolio> portfolios, CancellationToken cancellationToken);

    /// <summary>
    ///     The portfolios the load <paramref name="form" /> asks for brings in, one inside another before it, then those it leaves out that none of those lists. A trial takes those holding
    ///     one of its projects, directly or in a portfolio inside them that is not left out, a bulk import every one and a later import none.
    /// </summary>
    Task<IReadOnlyList<PortfolioTeam>> ChooseAsync(ImportLoadForm form, CancellationToken cancellationToken);
}
