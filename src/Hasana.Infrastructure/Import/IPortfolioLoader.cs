namespace Hasana.Infrastructure.Import;

/// <summary>Brings one crawled portfolio into Hasana with everything the crawl holds of it.</summary>
internal interface IPortfolioLoader
{
    /// <summary>
    ///     Adds a portfolio for the crawled portfolio, stamped with the load, with its Portfolio fields, its Portfolio members when it is private, and those of its items the load brought in
    ///     before it, with their values; what it loses goes into the Import report, and of one that is archived or that Asana did not share only that it was left out. Throws <see cref="ImportEndedException" /> once
    ///     the load is no longer running.
    /// </summary>
    Task LoadAsync(PortfolioLoad load, CancellationToken cancellationToken);
}
