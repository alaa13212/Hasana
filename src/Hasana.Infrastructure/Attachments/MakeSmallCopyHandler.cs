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

    /// <summary>How long the storage may take over one request.</summary>
    private static readonly TimeSpan STORAGE_LIMIT = TimeSpan.FromSeconds(60);

    /// <summary>How long the work on one picture may take once it is read.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>The wait before attachments copied meanwhile are looked for.</summary>
    private static readonly TimeSpan FOLLOW_UP_DELAY = TimeSpan.FromMinutes(1);

    public async Task HandleAsync(MakeSmallCopy job, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> rows = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.StorageKey == job.Key && attachment.Scan == ScanState.Ready);
        List<Attachment> found = await rows.AsNoTracking().ToListAsync(cancellationToken);
        if (found.Count == 0)
        {
            await DeleteAsync(job.Key, cancellationToken);
            return;
        }

        if (found.Find(attachment => attachment.ShouldGetSmallCopy) is not { } picture)
            return;

        if (!found.Exists(attachment => attachment.HasSmallCopy))
        {
            if (await TryMakeAsync(picture, cancellationToken) is not { } copy)
                return;

            using MemoryStream content = new(copy);
            await InTimeAsync(token => storage.SaveAsync(job.Key.ToSmallCopyKey(), content, token), cancellationToken);
        }

        List<AttachmentHolder> holders = await rows.Select(AttachmentHolder.Of).ToListAsync(cancellationToken);
        bool isMarked = false;
        foreach (IGrouping<(bool IsOnProject, long? HeldProjectId, bool IsInTemplate, bool IsOnNote, bool IsOnGoal), AttachmentHolder> held in holders.GroupBy(holder => (holder.ProjectId is not null, holder.HeldProjectId, holder.ProjectTemplateId is not null, holder.NoteKeeperId is not null, holder.GoalId is not null)))
        {
            IQueryable<Attachment> heldRows = held.Key switch
            {
                { HeldProjectId: { } projectId } => rows.Where(attachment => attachment.Form!.ProjectId == projectId || attachment.TaskTemplate!.ProjectId == projectId),
                { IsInTemplate: true } => rows.Where(attachment => attachment.ProjectTemplateId != null || attachment.TaskTemplate!.ProjectTemplateId != null),
                { IsOnNote: true } => rows,
                { IsOnGoal: true } => rows.Where(attachment => attachment.GoalId != null),
                { IsOnProject: true } => rows.Where(attachment => attachment.ProjectId != null),
                _ => rows.Where(attachment => attachment.TaskId != null),
            };
            await changes.ChangeHoldersAsync(held.ToList(), async () =>
            {
                if (!await MarkAsync(heldRows, cancellationToken) || isMarked)
                    return;

                await jobs.EnqueueAtAsync(job, clock.GetUtcNow() + FOLLOW_UP_DELAY, cancellationToken);
                isMarked = true;
            }, cancellationToken);
        }

        if (!isMarked)
            await DeleteAsync(job.Key, cancellationToken);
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
        byte[]? content = null;
        try
        {
            await InTimeAsync(async token => content = await storage.ReadContentAsync(picture, token), cancellationToken);
        }
        catch (FileNotFoundException)
        {
            logger.LogWarning("Small copies: the content of a picture is missing from storage. Key={Key}", picture.StorageKey);
        }

        return content;
    }

    private Task DeleteAsync(string key, CancellationToken cancellationToken) => InTimeAsync(token => storage.DeleteAsync(key.ToSmallCopyKey(), token), cancellationToken);

    /// <summary>Makes a request to the storage; throws when it takes longer than <see cref="STORAGE_LIMIT" />.</summary>
    private async Task InTimeAsync(Func<CancellationToken, Task> request, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = new(STORAGE_LIMIT, clock);
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            await request(time.Token).WaitAsync(time.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The storage did not answer within {STORAGE_LIMIT}.");
        }
    }

    /// <summary>Marks the attachments among <paramref name="rows" /> as having the small copy; false when there are none.</summary>
    private static async Task<bool> MarkAsync(IQueryable<Attachment> rows, CancellationToken cancellationToken)
    {
        List<Attachment> attachments = await rows.ToListAsync(cancellationToken);
        foreach (Attachment attachment in attachments)
            attachment.HasSmallCopy = true;

        return attachments.Count > 0;
    }
}
