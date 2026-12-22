namespace Hasana.Infrastructure.Import;

/// <summary>Makes the rows of the mapping for what a finished crawl brought.</summary>
internal interface IMappingRows
{
    /// <summary>Adds a row for each crawled project and each Asana user that has none, a project's with the Hasana team whose name best matches its Asana team and as a Delivery project when Asana planned it, else a Backlog, makes the rows of the portfolios those the crawl came across, and keeps the signers' notices true in the name of <paramref name="starterId" />.</summary>
    Task AddAsync(long starterId, CancellationToken cancellationToken);
}
