using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Hasana.Demo.Stores;

/// <summary>The containers of attached files: the site's own and one for each backup.</summary>
internal sealed class DemoFileStore(DemoFiles files)
{
    private readonly BlobServiceClient _account = new(files.ConnectionString);

    private BlobContainerClient Own => _account.GetBlobContainerClient(files.Container);

    /// <summary>Makes the site's container when the store has none.</summary>
    public Task PrepareAsync(CancellationToken cancellationToken) => Own.CreateIfNotExistsAsync(cancellationToken: cancellationToken);

    /// <summary>Copies every file of the site into the backup <paramref name="name" />.</summary>
    public Task BackUpAsync(string name, CancellationToken cancellationToken) => CopyAsync(Own, BackupOf(name), cancellationToken);

    /// <summary>Copies every file of the backup <paramref name="name" /> back to the site.</summary>
    public Task RestoreAsync(string name, CancellationToken cancellationToken) => CopyAsync(BackupOf(name), Own, cancellationToken);

    public Task DropBackupAsync(string name, CancellationToken cancellationToken) => BackupOf(name).DeleteIfExistsAsync(cancellationToken: cancellationToken);

    /// <summary>Deletes the site's files that were there before <paramref name="moment" />.</summary>
    public async Task DeleteBeforeAsync(DateTimeOffset moment, CancellationToken cancellationToken)
    {
        await foreach (BlobItem blob in Own.GetBlobsAsync(cancellationToken: cancellationToken))
        {
            if (blob.Properties.LastModified < moment)
                await Own.DeleteBlobIfExistsAsync(blob.Name, cancellationToken: cancellationToken);
        }
    }

    /// <summary>The container of the backup <paramref name="name" />, whose underscores a container name may not hold.</summary>
    private BlobContainerClient BackupOf(string name) => _account.GetBlobContainerClient(name.Replace('_', '-'));

    private static async Task CopyAsync(BlobContainerClient from, BlobContainerClient to, CancellationToken cancellationToken)
    {
        await to.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        await foreach (BlobItem blob in from.GetBlobsAsync(cancellationToken: cancellationToken))
        {
            await using Stream content = await from.GetBlobClient(blob.Name).OpenReadAsync(cancellationToken: cancellationToken);
            await to.GetBlobClient(blob.Name).UploadAsync(content, true, cancellationToken);
        }
    }
}
