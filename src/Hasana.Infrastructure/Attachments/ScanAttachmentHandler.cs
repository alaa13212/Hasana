using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Has a waiting file scanned, records the answer and has a small copy made of a clean picture and those named for a clean Wizard round told; deletes the content of an infected one and tells whoever uploaded it, once it is on a task or a project.</summary>
internal sealed class ScanAttachmentHandler(HasanaDbContext db, IWorkChanges changes, IAttachmentStorage storage, IMalwareScanner scanner, MalwareScanSettings settings, IJobQueue jobs, INoticeProducer notices, IWizardAsks wizardAsks, TimeProvider clock, ILogger<ScanAttachmentHandler> logger) : IJobHandler<ScanAttachment>
{
    /// <summary>How often a file is tried before the scanner's errors or missing content leave it unscannable.</summary>
    private const int MAX_FAILURES = 3;

    /// <summary>The wait before a file is tried again.</summary>
    private static readonly TimeSpan RETRY_DELAY = TimeSpan.FromMinutes(1);

    public async Task HandleAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        try
        {
            if (!await TryFinishAsync(job, cancellationToken))
                await RetryAsync(job, cancellationToken);
        }
        catch (ScanFailedException failure)
        {
            logger.LogWarning("Malware scanning: a file was not scanned and is tried again. Key={Key} Reason={Reason}", job.Key, failure.Message);
            await RetryAsync(job with { Failures = job.Failures + 1 }, cancellationToken);
        }
        catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(failure, "Malware scanning: a file could not be finished and is tried again. Key={Key}. Check that ClamAV answers at Hasana__ClamAv and that file storage can be read and written.", job.Key);
            db.ChangeTracker.Clear();
            await RetryAsync(job, cancellationToken);
        }
    }

    private Task RetryAsync(ScanAttachment job, CancellationToken cancellationToken) =>
        jobs.EnqueueAtAsync(job, clock.GetUtcNow() + RETRY_DELAY, cancellationToken);

    /// <summary>Whether nothing is left to do for the job's file; false while it waits for scanning to be turned on.</summary>
    private async Task<bool> TryFinishAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        string key = job.Key;
        IQueryable<Attachment> rows = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey == key);
        List<ScanState> found = await rows.Select(attachment => attachment.Scan).ToListAsync(cancellationToken);
        bool isInfected = found.Contains(ScanState.Infected);
        if (found.Contains(ScanState.Scanning))
        {
            if (!settings.IsEnabled)
                return false;

            ScanState state = await ScanAsync(job, cancellationToken);
            await changes.ChangeEachHolderAsync(rows, heldRows => RecordAsync(heldRows, state, cancellationToken), cancellationToken);
            if (await rows.AnyAsync(attachment => attachment.Scan == ScanState.Scanning, cancellationToken))
                return false;

            isInfected = state == ScanState.Infected;
        }

        if (isInfected)
            await storage.DeleteAsync(key, cancellationToken);

        return true;
    }

    private async Task<ScanState> ScanAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        try
        {
            await using Stream content = await storage.OpenAsync(job.Key, cancellationToken) ?? throw new ScanFailedException("The content is missing from storage.");
            ScanState state = await scanner.ScanAsync(content, cancellationToken);
            if (state == ScanState.Unscannable)
                logger.LogWarning("Malware scanning: ClamAV refused to check a file, which stays blocked. Key={Key}. Raise ClamAV's StreamMaxLength, MaxFileSize and MaxScanSize to at least Hasana__UploadCeilingMegabytes.", job.Key);

            return state;
        }
        catch (ScanFailedException failure) when (job.Failures + 1 >= MAX_FAILURES)
        {
            logger.LogWarning("Malware scanning: a file could not be scanned and stays blocked. Key={Key} Reason={Reason}", job.Key, failure.Message);
            return ScanState.Unscannable;
        }
    }

    private async Task RecordAsync(IQueryable<Attachment> rows, ScanState state, CancellationToken cancellationToken)
    {
        List<Attachment> scanned = await rows.Where(attachment => attachment.Scan == ScanState.Scanning).ToListAsync(cancellationToken);
        foreach (Attachment attachment in scanned)
        {
            attachment.Scan = state;
            if (state == ScanState.Infected && (attachment.TaskId ?? attachment.ProjectId) is not null)
                await notices.ProduceFileInfectedAsync(attachment, cancellationToken);
        }

        if (scanned.Find(attachment => attachment.ShouldGetSmallCopy) is { StorageKey: { } key })
            await jobs.EnqueueAsync(new MakeSmallCopy(key), cancellationToken);

        long[] roundIds = scanned.Where(attachment => attachment is { Scan: ScanState.Ready, IsOnTaskItself: true } && AttachmentMedia.IsJson(attachment.Name)).Select(attachment => attachment.Id).ToArray();
        if (roundIds.Length == 0)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await wizardAsks.TellNamedAsync(roundIds, cancellationToken);
    }
}
