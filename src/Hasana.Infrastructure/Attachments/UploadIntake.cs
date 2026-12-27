using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class UploadIntake(HasanaDbContext db, IAttachmentStorage storage, IJobQueue jobs, MalwareScanSettings scanning, TimeProvider clock, ILogger<UploadIntake> logger) : IUploadIntake
{
    /// <summary>How long an upload for a comment, a Form or a Task template waits to be sent or saved, unless a draft holds it.</summary>
    private static readonly TimeSpan DRAFT_LIFETIME = TimeSpan.FromDays(1);

    public ScanState FirstScanState => scanning.IsEnabled ? ScanState.Scanning : ScanState.Ready;

    public Task<T> StoreAsync<T>(FileIntake file, Func<StoredFile, Task<T>> attach, CancellationToken cancellationToken) =>
        StoreAsync([file], stored => attach(stored[0]), cancellationToken);

    public async Task<T> StoreAsync<T>(IReadOnlyList<FileIntake> files, Func<IReadOnlyList<StoredFile>, Task<T>> attach, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("Store files before the transaction that attaches them");

        if (files.Any(file => file.Length > file.Limit))
            throw new RefusedException(Refusal.AttachmentTooLarge);

        List<StoredFile> stored = new();
        List<string> keys = new();
        try
        {
            foreach (FileIntake file in files)
            {
                string key = StorageKeyExtensions.NewStorageKey();
                await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), clock.GetUtcNow() + DRAFT_LIFETIME, cancellationToken);
                keys.Add(key);
                stored.Add(await SaveAsync(key, file, cancellationToken));
            }

            return await attach(stored);
        }
        catch
        {
            foreach (string key in keys)
                await DropContentAsync(key);

            throw;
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
