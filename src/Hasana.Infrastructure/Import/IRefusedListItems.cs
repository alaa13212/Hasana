namespace Hasana.Infrastructure.Import;

/// <summary>Carries over what an earlier crawl read through the lists of a project or task that Asana refuses now.</summary>
internal interface IRefusedListItems
{
    /// <summary>
    ///     Counts among the items of <paramref name="round" /> each one that the stored copy of a list refused in that round leads to, directly or through the lists it shows, but for those of a task the round came across
    ///     itself. One that was never fetched waits to be.
    /// </summary>
    Task KeepAsync(int round, CancellationToken cancellationToken);
}
