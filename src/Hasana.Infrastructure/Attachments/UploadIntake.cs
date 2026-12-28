using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class UploadIntake(HasanaDbContext db, IAttachmentStorage storage, IUnsentUploads unsent, IJobQueue jobs, MalwareScanSettings scanning, ILogger<UploadIntake> logger) : IUploadIntake
{
    public ScanState FirstScanState => scanning.IsEnabled ? ScanState.Scanning : ScanState.Ready;

    public async Task<T> StoreAsync<T>(UploadBatch batch, Func<IReadOnlyList<StoredFile>, Task<T>> attach, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("Store files before the transaction that attaches them");

        if (batch.Files.Any(file => file.Length > file.Limit))
            throw new RefusedException(Refusal.AttachmentTooLarge);

        if (batch.Files.Count == 0)
            return await attach([]);

        IReadOnlyList<string> keys = await unsent.BeginAsync(batch, cancellationToken);
        List<StoredFile> stored = new();
        try
        {
            foreach ((FileIntake file, string key) in batch.Files.Zip(keys))
                stored.Add(await SaveAsync(key, file, cancellationToken));

            return await attach(stored);
        }
        catch
        {
            await DropUnheldAsync(keys);
            throw;
        }
        finally
        {
            await unsent.EndAsync(keys);
        }
    }

    public async Task FollowUpAsync(Attachment added, CancellationToken cancellationToken)
    {
        if (added is { Scan: ScanState.Scanning, StorageKey: { } key })
            await jobs.EnqueueAsync(new ScanAttachment(key), cancellationToken);
        else if (added.ShouldGetSmallCopy)
            await jobs.EnqueueAsync(new MakeSmallCopy(added.StorageKey!), cancellationToken);
    }

    /// <summary>Saves the content of <paramref name="file" /> under <paramref name="key" />; refuses one over its limit.</summary>
    private async Task<StoredFile> SaveAsync(string key, FileIntake file, CancellationToken cancellationToken)
    {
        await using LimitedStream content = new(file.Content, file.Limit, AttachmentMedia.IsJson(file.Name) ? WizardRound.MAX_BYTES : 0);
        try
        {
            await storage.SaveAsync(key, content, cancellationToken);
        }
        catch (Exception failure) when (content.IsOverLimit && failure is not RefusedException)
        {
            logger.LogWarning(failure, "Attachment storage: the storage failed while refusing an upload over the size limit. Key={Key}. Check its rights to write and delete.", key);
            throw new RefusedException(Refusal.AttachmentTooLarge);
        }

        return new StoredFile(new Attachment { Name = AttachmentName.Clean(file.Name), StorageKey = key, Size = content.Count }, content.Whole);
    }

    /// <summary>Deletes what a failed upload stored under <paramref name="keys" />, but for what a saved attachment holds; deletes nothing when the attachments cannot be read.</summary>
    private async Task DropUnheldAsync(IReadOnlyList<string> keys)
    {
        List<string?> held;
        try
        {
            held = await db.Attachments.IgnoreQueryFilters().Where(attachment => keys.Contains(attachment.StorageKey!)).Select(attachment => attachment.StorageKey).ToListAsync(CancellationToken.None);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Attachment storage: whether a failed upload was saved could not be read; the ReleaseAttachmentContent jobs delete what was not. Keys={Keys}", string.Join(", ", keys));
            return;
        }

        foreach (string key in keys.Where(key => !held.Contains(key)))
            await DropContentAsync(key);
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
