using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Has a waiting file scanned and records the answer; deletes the content of an infected one and tells whoever uploaded it.</summary>
internal sealed class ScanAttachmentHandler(HasanaDbContext db, IWorkChanges changes, IAttachmentStorage storage, IMalwareScanner scanner, MalwareScanSettings settings, IJobQueue jobs, INoticeProducer notices, TimeProvider clock, ILogger<ScanAttachmentHandler> logger) : IJobHandler<ScanAttachment>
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
        var found = await rows.Select(attachment => new { attachment.TaskId, attachment.ProjectId, attachment.Scan }).ToListAsync(cancellationToken);
        bool isInfected = found.Any(row => row.Scan == ScanState.Infected);
        if (found.Any(row => row.Scan == ScanState.Scanning))
        {
            if (!settings.IsEnabled)
                return false;

            ScanState state = await ScanAsync(job, cancellationToken);
            long[] projectIds = found.Select(row => row.ProjectId).OfType<long>().Distinct().ToArray();
            if (projectIds.Length > 0)
                await changes.ChangeProjectsAsync(projectIds, () => RecordAsync(rows, state, cancellationToken), cancellationToken);
            else
                await changes.ChangeTasksAsync(found.Select(row => row.TaskId!.Value).Distinct().ToArray(), () => RecordAsync(rows, state, cancellationToken), cancellationToken);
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
        foreach (Attachment attachment in await rows.Where(attachment => attachment.Scan == ScanState.Scanning).ToListAsync(cancellationToken))
        {
            attachment.Scan = state;
            if (state == ScanState.Infected)
                await notices.ProduceFileInfectedAsync(attachment, cancellationToken);
        }
    }
}
