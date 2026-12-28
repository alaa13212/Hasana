using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>Copies the files attached to crawled tasks and task templates into Hasana's storage.</summary>
internal interface IImportFiles
{
    /// <summary>
    ///     Copies the files kept by Asana among <paramref name="attachments" />, as Asana lists them, from the crawl into storage, by the Asana ids of the attachments; each
    ///     is to be scanned for malware when scanning is on. A file the crawl did not store is left out, and a
    ///     copy no attachment holds after a day is deleted.
    /// </summary>
    Task<IReadOnlyDictionary<string, StoredFile>> CopyAsync(IEnumerable<JsonObject> attachments, StoredRawItems items, CancellationToken cancellationToken);

    /// <summary>Deletes <paramref name="files" /> from storage, logging a failure to do so. Once the storage does not answer in time, it leaves the rest. A file left is deleted a day after it was copied.</summary>
    Task DiscardAsync(IEnumerable<StoredFile> files);
}
