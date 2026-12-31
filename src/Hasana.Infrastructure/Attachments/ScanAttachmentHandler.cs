using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Has a waiting file scanned, records the answer and has a small copy made of a clean picture and those named for a clean Wizard round told; deletes the content of an infected one, makes the Expected deliverables handed over as it missing again, and tells their assignee and whoever uploaded it, once it is on a task or a project.</summary>
internal sealed class ScanAttachmentHandler(HasanaDbContext db, IWorkChanges changes, IAttachmentStorage storage, IMalwareScanner scanner, MalwareScanSettings settings, IJobQueue jobs, INoticeProducer notices, IWizardAsks wizardAsks, IExpectedMoves expected, IChangeActor actor, TimeProvider clock, ILogger<ScanAttachmentHandler> logger) : IJobHandler<ScanAttachment>
{
    /// <summary>How often a file is tried before the scanner's failures or missing content leave it unscannable.</summary>
    private const int MAX_FAILURES = 3;

    /// <summary>The number of failures from which the wait before the next try grows no more.</summary>
    private const int LONGEST_WAIT_FAILURES = 5;

    /// <summary>The wait before a file is tried again while ClamAV or file storage is away, or scanning is off.</summary>
    private static readonly TimeSpan OUTAGE_DELAY = TimeSpan.FromMinutes(1);

    /// <summary>The longest wait after tries that leave open whether the file or ClamAV is at fault.</summary>
    private static readonly TimeSpan LONGEST_UNCLEAR_DELAY = TimeSpan.FromDays(1);

    /// <summary>The longest wait for whoever holds what a file is on.</summary>
    private static readonly TimeSpan HOLD_TIMEOUT = TimeSpan.FromSeconds(2);

    public async Task HandleAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        try
        {
            if (job.Answer is null && await RowsOf(job).AnyAsync(attachment => attachment.Scan == ScanState.Scanning, cancellationToken))
            {
                if (!settings.IsEnabled)
                {
                    await RetryAsync(job, OUTAGE_DELAY, cancellationToken);
                    return;
                }

                job = new ScanAttachment(job.Key, Answer: await ScanAsync(job, cancellationToken));
            }

            if (!await TryFinishAsync(job, cancellationToken))
                await RetryAsync(job, OUTAGE_DELAY, cancellationToken);
        }
        catch (ScanFailedException failure)
        {
            logger.LogWarning("Malware scanning: a file was not scanned and is tried again. Key={Key} Reason={Reason}", job.Key, failure.Message);
            await RetryAfterFailureAsync(job, cancellationToken);
        }
        catch (ScanUnclearException failure)
        {
            logger.LogWarning(failure, "Malware scanning: a file was not scanned, and is tried again after a wait that doubles each time because ClamAV fails on other content too. Key={Key} UnclearTries={UnclearTries}. Check ClamAV's log, memory and temporary space.", job.Key, job.UnclearTries + 1);
            await RetryAfterUnclearTryAsync(job, cancellationToken);
        }
        catch (Exception failure) when (job.Answer is not null && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(failure, "Malware scanning: the answer for a file could not be recorded, or an infected file not deleted, and is tried again without a new scan. Key={Key} Answer={Answer}", job.Key, job.Answer);
            db.ChangeTracker.Clear();
            await RetryAfterFailureAsync(job, cancellationToken);
        }
        catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(failure, "Malware scanning: a file could not be finished and is tried again. Key={Key}. Check that ClamAV answers at Hasana__ClamAv and that file storage can be read and written.", job.Key);
            db.ChangeTracker.Clear();
            await RetryAsync(job, OUTAGE_DELAY, cancellationToken);
        }
    }

    /// <summary>Counts a failure and tries again after a wait that grows with their number, up to a limit.</summary>
    private Task RetryAfterFailureAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        int failures = job.Failures + 1;
        return RetryAsync(job with { Failures = failures, UnclearTries = 0 }, JobLeases.RetryDelay(Math.Min(failures, LONGEST_WAIT_FAILURES)), cancellationToken);
    }

    /// <summary>Tries again after a wait that doubles with each unclear try in a row, up to <see cref="LONGEST_UNCLEAR_DELAY" />.</summary>
    private Task RetryAfterUnclearTryAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        double minutes = Math.Min(Math.Pow(2, job.UnclearTries), LONGEST_UNCLEAR_DELAY.TotalMinutes);
        return RetryAsync(job with { UnclearTries = job.UnclearTries + 1 }, TimeSpan.FromMinutes(minutes), cancellationToken);
    }

    private Task RetryAsync(ScanAttachment job, TimeSpan delay, CancellationToken cancellationToken) =>
        jobs.EnqueueAtAsync(job, clock.GetUtcNow() + delay, cancellationToken);

    /// <summary>The attachments with the job's content, removed ones too.</summary>
    private IQueryable<Attachment> RowsOf(ScanAttachment job) => db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey == job.Key);

    /// <summary>Records the job's answer, if it has one, and deletes infected content; false while an attachment still waits for an answer.</summary>
    private async Task<bool> TryFinishAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> rows = RowsOf(job);
        if (job.Answer is { } answer)
            await changes.ChangeEachHolderAsync(new EachHolderChange(rows.Where(attachment => attachment.Scan == ScanState.Scanning), heldRows => RecordAsync(heldRows, answer, cancellationToken), HOLD_TIMEOUT), cancellationToken);

        List<ScanState> found = await rows.Select(attachment => attachment.Scan).ToListAsync(cancellationToken);
        if (found.Contains(ScanState.Scanning))
            return false;

        if (job.Answer == ScanState.Infected || found.Contains(ScanState.Infected))
            await clock.AskStorageAsync(token => storage.DeleteAsync(job.Key, token), cancellationToken);

        return true;
    }

    private async Task<ScanState> ScanAsync(ScanAttachment job, CancellationToken cancellationToken)
    {
        try
        {
            await using Stream content = await clock.AskStorageAsync(token => storage.OpenAsync(job.Key, token), cancellationToken) ?? throw new ScanFailedException("The content is missing from storage.");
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
            attachment.Scan = state;

        if (state == ScanState.Infected)
        {
            await FollowInfectedAsync(scanned, cancellationToken);
            return;
        }

        if (scanned.Find(attachment => attachment.ShouldGetSmallCopy) is { StorageKey: { } key })
            await jobs.EnqueueAsync(new MakeSmallCopy(key), cancellationToken);

        long[] roundIds = scanned.Where(attachment => attachment is { Scan: ScanState.Ready, IsOnTaskItself: true } && AttachmentMedia.IsJson(attachment.Name)).Select(attachment => attachment.Id).ToArray();
        if (roundIds.Length == 0)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await wizardAsks.TellNamedAsync(roundIds, cancellationToken);
    }

    /// <summary>Has the Expected deliverables handed over as <paramref name="infected" /> follow, and tells whom it concerns of each file on a task or a project.</summary>
    private async Task FollowInfectedAsync(IReadOnlyCollection<Attachment> infected, CancellationToken cancellationToken)
    {
        actor.ActAs(SystemActor.HASANA);
        IReadOnlyList<Attachment> told = await expected.LoseInfectedAsync(infected, cancellationToken);
        await notices.ProduceFilesInfectedAsync(infected.Where(file => (file.TaskId ?? file.ProjectId) is not null).Except(told), cancellationToken);
    }
}
