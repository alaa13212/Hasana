using Hasana.Application.Attachments;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class PlannedDeletes(IAttachmentStorage storage, TimeProvider clock, ILogger<PlannedDeletes> logger) : IPlannedDeletes
{
    public async Task DeleteAsync(IEnumerable<string> keys)
    {
        foreach (string key in keys)
        {
            try
            {
                await clock.AskStorageAsync(token => storage.DeleteAsync(key, token), CancellationToken.None);
            }
            catch (TimeoutException silence)
            {
                logger.LogWarning(silence, "Attachment storage: the storage did not answer the delete of {Key}; the ReleaseAttachmentContent jobs delete it and the files after it.", key);
                return;
            }
            catch (Exception failure)
            {
                logger.LogWarning(failure, "Attachment storage: {Key} could not be deleted; the ReleaseAttachmentContent job deletes it.", key);
            }
        }
    }
}
