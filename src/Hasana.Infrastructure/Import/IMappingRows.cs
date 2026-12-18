namespace Hasana.Infrastructure.Import;

/// <summary>Makes the rows of the mapping for what a finished crawl brought, inside the transaction that holds the import.</summary>
internal interface IMappingRows
{
    /// <summary>
    ///     Adds a row for each crawled project and each Asana user that has none, a project's prefilled with the Hasana team whose name best matches its Asana team,
    ///     and tells the signers of the project rows in the name of <paramref name="starterId" />; rows that exist are kept; the caller saves.
    /// </summary>
    Task AddAsync(long starterId, CancellationToken cancellationToken);
}
