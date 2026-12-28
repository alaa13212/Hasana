using System.Linq.Expressions;
using Hasana.Application.Attachments;
using Hasana.Application.Drafts;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class UnsentUploads(HasanaDbContext db, IVisibility visibility, IDraftPlaces places, IJobQueue jobs, TimeProvider clock, ILogger<UnsentUploads> logger) : IUnsentUploads
{
    public async Task<IReadOnlyList<string>> BeginAsync(UploadBatch batch, CancellationToken cancellationToken)
    {
        List<string> keys = batch.Files.Select(_ => StorageKeyExtensions.NewStorageKey()).ToList();
        if (batch.PersonId is not { } personId)
        {
            await db.ChangeTogetherAsync(() => PlanReleaseAsync(keys, cancellationToken));
            return keys;
        }

        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            await RequireRoomAsync(personId, batch, cancellationToken);
            db.UploadsInProgress.AddRange(batch.Files.Zip(keys, (file, key) => new UploadInProgress { StorageKey = key, PersonId = personId, Size = SizeOf(file) }));
            await PlanReleaseAsync(keys, cancellationToken);
        });
        return keys;
    }

    public async Task EndAsync(IReadOnlyList<string> keys)
    {
        try
        {
            await db.UploadsInProgress.Where(upload => keys.Contains(upload.StorageKey)).ExecuteDeleteAsync(CancellationToken.None);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Attachment storage: ended uploads could not be uncounted; the ReleaseAttachmentContent jobs uncount them. Keys={Keys}", string.Join(", ", keys));
        }
    }

    private static long SizeOf(FileIntake file) => file.Length ?? file.Limit;

    /// <summary>Has the content under each of <paramref name="keys" /> deleted once <see cref="Attachment.UNSENT_LIFETIME" /> is over, unless an attachment holds it for good or a draft has it then.</summary>
    private async Task PlanReleaseAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        DateTimeOffset end = clock.GetUtcNow() + Attachment.UNSENT_LIFETIME;
        foreach (string key in keys)
            await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), end, cancellationToken);
    }

    /// <summary>
    ///     Refuses unless the files of <paramref name="batch" /> fit beside the unsent files of the person with <paramref name="personId" />, whose row is held. The uploads under way are read before the stored files,
    ///     so that one ending in between is met at least once, and is counted once by its key.
    /// </summary>
    private async Task RequireRoomAsync(long personId, UploadBatch batch, CancellationToken cancellationToken)
    {
        IReadOnlyList<FileIntake> files = batch.Files;
        Dictionary<string, long> sizes = await db.UploadsInProgress.Where(upload => upload.PersonId == personId).ToDictionaryAsync(upload => upload.StorageKey, upload => upload.Size, cancellationToken);
        if (!batch.IsSentAtOnce)
        {
            foreach (KeptFile file in await ReadWaitingAsync(personId, cancellationToken))
                sizes[file.Key] = file.Size;
        }

        if (sizes.Count + files.Count > Attachment.MAX_UNSENT || sizes.Values.Sum() + files.Sum(SizeOf) > files.Max(file => file.Limit) * Attachment.MAX_UNSENT_SIZE_LIMITS)
            throw new RefusedException(Refusal.TooManyUnsentFiles);
    }

    /// <summary>The stored files of the person with <paramref name="personId" /> that wait to be sent. A Text picture no saved text has shown waits for <see cref="Attachment.UNSENT_LIFETIME" />, and for as long as a draft of theirs shows it. Files only a draft they can no longer read holds are left out.</summary>
    private async Task<List<KeptFile>> ReadWaitingAsync(long personId, CancellationToken cancellationToken)
    {
        IQueryable<Attachment> readable = db.ReadableAttachments(await visibility.GetScopeAsync(cancellationToken));
        DateTimeOffset since = clock.GetUtcNow() - Attachment.UNSENT_LIFETIME;
        long[] inDrafts = await FindInDraftsAsync(personId, cancellationToken);
        Expression<Func<Attachment, bool>> isWaiting = Attachment.IS_PICTURE_NEVER_SHOWN.And(file => file.AddedAt > since || inDrafts.Contains(file.Id)).Or(file => file.IsDraft && (file.DraftId == null || readable.Any(own => own.Id == file.Id)));
        return await db.Attachments.Where(file => file.AddedById == personId && file.StorageKey != null).Where(isWaiting)
            .Select(file => new KeptFile(file.StorageKey!, file.Size)).ToListAsync(cancellationToken);
    }

    /// <summary>The ids of the attachments that the texts of the drafts of the person with <paramref name="personId" /> name, of those they can still read.</summary>
    private async Task<long[]> FindInDraftsAsync(long personId, CancellationToken cancellationToken)
    {
        List<Draft> drafts = await db.Drafts.AsNoTracking().Where(draft => draft.AuthorId == personId
                && (draft.Text.Contains(TextPictureExtensions.ATTACHMENT_ADDRESS) || draft.NextSteps.Contains(TextPictureExtensions.ATTACHMENT_ADDRESS))).ToListAsync(cancellationToken);
        if (drafts.Count == 0)
            return [];

        IReadOnlyDictionary<DraftPlace, DraftItem> readable = await places.ReadAsync(drafts.Select(draft => draft.Place).ToList(), cancellationToken);
        return drafts.Where(draft => readable.ContainsKey(draft.Place)).SelectMany(draft => draft.Text.NamedAttachmentIds().Concat(draft.NextSteps.NamedAttachmentIds())).Distinct().ToArray();
    }

    /// <summary>A stored file: the key it is stored under, and its size in bytes.</summary>
    private readonly record struct KeptFile(string Key, long Size);
}
