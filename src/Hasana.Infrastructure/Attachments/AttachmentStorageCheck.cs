using Hasana.Application.Attachments;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Asks the storage for one change as the process starts, and logs an error when it cannot be made.</summary>
internal sealed class AttachmentStorageCheck(IAttachmentStorage storage, ILogger<AttachmentStorageCheck> logger) : BackgroundService
{
    private const string KEY_FORMAT = "N";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            await storage.DeleteAsync(Guid.NewGuid().ToString(KEY_FORMAT), stoppingToken);
        }
        catch (Exception unreachable) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(unreachable, "Attachment storage cannot be used. File uploads and downloads fail until it is back; check its address, credentials and bucket or container.");
        }
    }
}
