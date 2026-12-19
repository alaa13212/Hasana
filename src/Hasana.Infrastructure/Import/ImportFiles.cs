using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportFiles(IAttachmentStorage storage, MalwareScanSettings scanning, ILogger<ImportFiles> logger) : IImportFiles
{
    public async Task<IReadOnlyDictionary<string, StoredFile>> CopyAsync(IEnumerable<TaskNode> nodes, RawProjectItems items, CancellationToken cancellationToken)
    {
        Dictionary<string, StoredFile> files = new();
        foreach (JsonObject attachment in nodes.SelectMany(node => node.WithDescendants()).SelectMany(node => node.Attachments.RecordsOf()))
        {
            if (attachment.GidOf() is not { } gid || files.ContainsKey(gid) || await items.FileKeyOfAsync(gid, cancellationToken) is not { } rawKey)
                continue;

            await using Stream? content = await storage.OpenAsync(rawKey, cancellationToken);
            if (content is null)
                continue;

            string key = StorageKeyExtensions.NewStorageKey();
            await storage.SaveAsync(key, content, cancellationToken);
            files[gid] = new StoredFile(key, content.Length, scanning.IsEnabled ? ScanState.Scanning : ScanState.Ready);
        }

        return files;
    }

    public async Task DiscardAsync(IEnumerable<StoredFile> files)
    {
        foreach (StoredFile file in files)
        {
            try
            {
                await storage.DeleteAsync(file.Key, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Asana import: a file copied for an import that did not go on could not be deleted. Key={Key}", file.Key);
            }
        }
    }
}
