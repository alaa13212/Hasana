using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportFiles(IAttachmentStorage storage, MalwareScanSettings scanning, IJobQueue jobs, IPlannedDeletes deletes, TimeProvider clock) : IImportFiles
{
    /// <summary>How long a copied file waits for the attachment that holds it.</summary>
    private static readonly TimeSpan COPY_LIFETIME = TimeSpan.FromDays(1);

    public async Task<IReadOnlyDictionary<string, StoredFile>> CopyAsync(IEnumerable<TaskNode> nodes, StoredRawItems items, CancellationToken cancellationToken)
    {
        Dictionary<string, StoredFile> files = new();
        foreach (JsonObject attachment in nodes.SelectMany(node => node.Attachments.RecordsOf()))
        {
            if (attachment.GidOf() is not { } gid || files.ContainsKey(gid) || await items.FileKeyOfAsync(gid, cancellationToken) is not { } rawKey)
                continue;

            await using Stream? content = await storage.OpenAsync(rawKey, cancellationToken);
            if (content is null)
                continue;

            string key = StorageKeyExtensions.NewStorageKey();
            await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), clock.GetUtcNow() + COPY_LIFETIME, cancellationToken);
            await storage.SaveAsync(key, content, cancellationToken);
            files[gid] = new StoredFile(key, content.Length, scanning.IsEnabled ? ScanState.Scanning : ScanState.Ready);
        }

        return files;
    }

    public Task DiscardAsync(IEnumerable<StoredFile> files) => deletes.DeleteAsync(files.Select(file => file.Key));
}
