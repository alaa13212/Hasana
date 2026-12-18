namespace Hasana.Infrastructure.Import;

/// <summary>Copies the files attached to crawled tasks into Hasana's storage.</summary>
internal interface IImportFiles
{
    /// <summary>
    ///     Copies the files kept by Asana that <paramref name="nodes" /> and their subtasks list from the crawl into storage, by the Asana ids of the attachments; each
    ///     is to be scanned for malware when scanning is on. A file the crawl did not store is left out.
    /// </summary>
    Task<IReadOnlyDictionary<string, StoredFile>> CopyAsync(IEnumerable<TaskNode> nodes, RawProjectItems items, CancellationToken cancellationToken);

    /// <summary>Deletes <paramref name="files" /> from storage, logging one that cannot be deleted.</summary>
    Task DiscardAsync(IEnumerable<StoredFile> files);
}
