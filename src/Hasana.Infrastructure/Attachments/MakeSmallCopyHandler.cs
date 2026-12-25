using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Makes the small copy of a ready picture, keeps it beside the picture and marks every attachment of the picture as having it; one that cannot be made is left out.</summary>
internal sealed class MakeSmallCopyHandler(HasanaDbContext db, IWorkChanges changes, IAttachmentStorage storage, ISmallCopyMaker maker, IJobQueue jobs, TimeProvider clock, ILogger<MakeSmallCopyHandler> logger) : IJobHandler<MakeSmallCopy>
{
    /// <summary>The largest file a small copy is made of.</summary>
    private const long MAX_BYTES = 50 * 1024 * 1024;

    /// <summary>How long the storage may take over one picture.</summary>
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(60);

    /// <summary>How long the work on one picture may take once it is read.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>The wait before attachments copied meanwhile are looked for.</summary>
    private static readonly TimeSpan FOLLOW_UP_DELAY = TimeSpan.FromMinutes(1);

    public async Task HandleAsync(MakeSmallCopy job, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> rows = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey == job.Key && attachment.Scan == ScanState.Ready);
        List<Attachment> found = await rows.AsNoTracking().ToListAsync(cancellationToken);
        if (found.Find(attachment => attachment.ShouldGetSmallCopy) is not { } picture)
            return;

        if (!found.Exists(attachment => attachment.HasSmallCopy))
        {
            if (await TryMakeAsync(picture, cancellationToken) is not { } copy)
                return;

            using MemoryStream content = new(copy);
            await storage.SaveAsync(job.Key.ToSmallCopyKey(), content, cancellationToken);
        }

        List<AttachmentHolder> holders = await rows.Select(AttachmentHolder.Of).ToListAsync(cancellationToken);
        bool isMarked = false;
        if (holders.Count > 0)
            await changes.ChangeHoldersAsync(holders, async () => isMarked = await MarkAsync(rows, job, cancellationToken), cancellationToken);

        if (!isMarked)
            await storage.DeleteAsync(job.Key.ToSmallCopyKey(), cancellationToken);
    }

    /// <summary>The small copy of <paramref name="picture" />; null when none can be made of it.</summary>
    private async Task<byte[]?> TryMakeAsync(Attachment picture, CancellationToken cancellationToken)
    {
        if (picture.Size > MAX_BYTES)
        {
            logger.LogInformation("Small copies: a picture is too large for one and keeps its icon. Key={Key} Size={Size} Limit={Limit}", picture.StorageKey, picture.Size, MAX_BYTES);
            return null;
        }

        if (await ReadAsync(picture, cancellationToken) is not { } content)
            return null;

        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(WORK_LIMIT);
        byte[]? copy = null;
        try
        {
            copy = maker.TryMake(content, time.Token);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Small copies: reading a picture failed. Key={Key}", picture.StorageKey);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (copy is null)
            logger.LogInformation("Small copies: none could be made of a picture, which keeps its icon. Key={Key} IsOutOfTime={IsOutOfTime}", picture.StorageKey, time.IsCancellationRequested);

        return copy;
    }

    /// <summary>The content of <paramref name="picture" />; null when the storage has none.</summary>
    private async Task<byte[]?> ReadAsync(Attachment picture, CancellationToken cancellationToken)
    {
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(READ_LIMIT);
        try
        {
            return await storage.ReadContentAsync(picture, time.Token);
        }
        catch (FileNotFoundException)
        {
            logger.LogWarning("Small copies: the content of a picture is missing from storage. Key={Key}", picture.StorageKey);
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The storage did not give the picture {picture.StorageKey} within {READ_LIMIT}.");
        }
    }

    /// <summary>Marks the attachments among <paramref name="rows" /> as having the small copy and queues the job once more; false when there are none.</summary>
    private async Task<bool> MarkAsync(IQueryable<Attachment> rows, MakeSmallCopy job, CancellationToken cancellationToken)
    {
        List<Attachment> attachments = await rows.ToListAsync(cancellationToken);
        if (attachments.Count == 0)
            return false;

        foreach (Attachment attachment in attachments)
            attachment.HasSmallCopy = true;

        await jobs.EnqueueAtAsync(job, clock.GetUtcNow() + FOLLOW_UP_DELAY, cancellationToken);
        return true;
    }
}
