using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class UploadIntake(IAttachmentStorage storage, IJobQueue jobs, MalwareScanSettings scanning, TimeProvider clock, ILogger<UploadIntake> logger) : IUploadIntake
{
    /// <summary>How long an upload for a comment, a Form or a Task template waits to be sent or saved, unless a draft holds it.</summary>
    private static readonly TimeSpan DRAFT_LIFETIME = TimeSpan.FromDays(1);

    public ScanState FirstScanState => scanning.IsEnabled ? ScanState.Scanning : ScanState.Ready;

    public async Task<T> StoreAsync<T>(FileIntake file, Func<StoredFile, Task<T>> attach, CancellationToken cancellationToken)
    {
        if (file.Length > file.Limit)
            throw new RefusedException(Refusal.AttachmentTooLarge);

        string key = StorageKeyExtensions.NewStorageKey();
        await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), clock.GetUtcNow() + DRAFT_LIFETIME, cancellationToken);
        await using LimitedStream content = new(file.Content, file.Limit, AttachmentMedia.IsJson(file.Name) ? WizardRound.MAX_BYTES : 0);
        try
        {
            await storage.SaveAsync(key, content, cancellationToken);
            return await attach(new StoredFile(new Attachment { Name = AttachmentName.Clean(file.Name), StorageKey = key, Size = content.Count }, content.Whole));
        }
        catch (Exception failure)
        {
            await DropContentAsync(key);
            if (!content.IsOverLimit || failure is RefusedException)
                throw;

            logger.LogWarning(failure, "Attachment storage: the storage failed while refusing an upload over the size limit. Key={Key}. Check its rights to write and delete.", key);
            throw new RefusedException(Refusal.AttachmentTooLarge);
        }
    }

    public async Task FollowUpAsync(Attachment added, CancellationToken cancellationToken)
    {
        if (added is { Scan: ScanState.Scanning, StorageKey: { } key })
            await jobs.EnqueueAsync(new ScanAttachment(key), cancellationToken);
        else if (added.ShouldGetSmallCopy)
            await jobs.EnqueueAsync(new MakeSmallCopy(added.StorageKey!), cancellationToken);
    }

    /// <summary>Deletes what a failed upload stored, logging a failure to do so.</summary>
    private async Task DropContentAsync(string key)
    {
        try
        {
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Attachment storage: deleting {Key} after a failed upload failed; the ReleaseAttachmentContent job deletes it.", key);
        }
    }
}
