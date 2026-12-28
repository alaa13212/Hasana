using Hasana.Application.Attachments;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Asks the storage for one change as the process starts, and logs an error when it cannot be made.</summary>
internal sealed class AttachmentStorageCheck(IAttachmentStorage storage, IConfiguration configuration, TimeProvider clock, ILogger<AttachmentStorageCheck> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            await clock.AskStorageAsync(token => storage.DeleteAsync(StorageKeyExtensions.NewStorageKey(), token), stoppingToken);
        }
        catch (Exception unreachable) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(unreachable, "Attachment storage cannot be used. Storage={Storage} Bucket={Bucket} Container={Container}. File uploads and downloads fail until it is back; check its address, credentials and bucket or container.",
                configuration[AttachmentStorageSettings.KIND_KEY], configuration[S3StorageSettings.BUCKET_KEY], configuration[AzureBlobStorageSettings.CONTAINER_KEY]);
        }
    }
}
