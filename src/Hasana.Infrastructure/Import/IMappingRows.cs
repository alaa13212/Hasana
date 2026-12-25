namespace Hasana.Infrastructure.Import;

/// <summary>Keeps the rows of the mapping true to what a finished crawl brought.</summary>
internal interface IMappingRows
{
    /// <summary>Adds a row for each crawled project that has none, with the Hasana team whose name best matches its Asana team and as a Delivery project when Asana planned it, else a Backlog, makes the People table say what the crawl says of each Asana user, makes the rows of the portfolios, the goals and the Goal team rows those the crawl came across, and keeps the signers' notices true in the name of <paramref name="starterId" />.</summary>
    Task SyncAsync(long starterId, CancellationToken cancellationToken);
}
