using Hasana.Application.Import;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>The rows of the mapping for the portfolios a finished crawl brought.</summary>
internal interface IPortfolioRows
{
    /// <summary>
    ///     Makes the rows those of the portfolios the crawl read with what they list, keeping the teams chosen; one Asana did not share, in itself or in what it lists, has none. The caller
    ///     saves.
    /// </summary>
    Task SyncAsync(CancellationToken cancellationToken);

    /// <summary>The id of the team each of <paramref name="portfolios" /> goes to as the project rows stand, by the portfolio's id; null for one that has none.</summary>
    Task<IReadOnlyDictionary<long, long?>> ReadTeamsAsync(IReadOnlyCollection<AsanaPortfolio> portfolios, CancellationToken cancellationToken);

    /// <summary>
    ///     The portfolios the load <paramref name="form" /> asks for brings in, one inside another before it, then the archived ones it leaves out that none of those lists. A trial takes those
    ///     holding one of its projects, directly or in a portfolio inside them that is not archived, a bulk import every one and a later import none.
    /// </summary>
    Task<IReadOnlyList<AsanaPortfolio>> ChooseAsync(ImportLoadForm form, CancellationToken cancellationToken);
}
