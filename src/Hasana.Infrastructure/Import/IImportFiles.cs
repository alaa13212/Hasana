namespace Hasana.Infrastructure.Import;

/// <summary>Copies the files attached to crawled tasks into Hasana's storage.</summary>
internal interface IImportFiles
{
    /// <summary>
    ///     Copies the files kept by Asana that <paramref name="nodes" /> list from the crawl into storage, by the Asana ids of the attachments; each
    ///     is to be scanned for malware when scanning is on. A file the crawl did not store is left out, and a
    ///     copy no attachment holds after a day is deleted.
    /// </summary>
    Task<IReadOnlyDictionary<string, StoredFile>> CopyAsync(IEnumerable<TaskNode> nodes, StoredRawItems items, CancellationToken cancellationToken);

    /// <summary>Deletes <paramref name="files" /> from storage, logging a failure to do so. Once the storage does not answer in time, it leaves the rest. A file left is deleted a day after it was copied.</summary>
    Task DiscardAsync(IEnumerable<StoredFile> files);
}
