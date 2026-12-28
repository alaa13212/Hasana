using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class UnsentUploads(HasanaDbContext db, IVisibility visibility, IJobQueue jobs, TimeProvider clock, ILogger<UnsentUploads> logger) : IUnsentUploads
{
    /// <summary>How long an upload for a comment, a Form or a Task template waits to be sent or saved, unless a draft holds it, and how long a Text picture no text has shown yet counts as unsent.</summary>
    private static readonly TimeSpan UNSENT_LIFETIME = TimeSpan.FromDays(1);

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

    /// <summary>Has the content under each of <paramref name="keys" /> deleted once <see cref="UNSENT_LIFETIME" /> is over, unless an attachment holds it for good or a draft has it then.</summary>
    private async Task PlanReleaseAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken)
    {
        DateTimeOffset end = clock.GetUtcNow() + UNSENT_LIFETIME;
        foreach (string key in keys)
            await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), end, cancellationToken);
    }

    /// <summary>
    ///     Refuses unless the files of <paramref name="batch" /> fit beside the unsent files of the person with <paramref name="personId" />, whose row is held. Those of a draft they can no longer read do not count,
    ///     as they cannot remove them. A Text picture no text has shown has the time it was added in <see cref="Attachment.LeftTextAt" />.
    /// </summary>
    private async Task RequireRoomAsync(long personId, UploadBatch batch, CancellationToken cancellationToken)
    {
        IReadOnlyList<FileIntake> files = batch.Files;
        IQueryable<Attachment> readable = db.ReadableAttachments(await visibility.GetScopeAsync(cancellationToken));
        DateTimeOffset since = clock.GetUtcNow() - UNSENT_LIFETIME;
        IQueryable<Attachment> stored = db.Attachments;
        IQueryable<long> waiting = stored.Where(file => file.AddedById == personId && (file.IsDraft && (file.DraftId == null || readable.Any(own => own.Id == file.Id)) || file.IsTextPicture && file.LeftTextAt == file.AddedAt && file.AddedAt > since)).Select(file => file.Size);
        IQueryable<long> beingReceived = db.UploadsInProgress.Where(upload => upload.PersonId == personId && !stored.Any(file => file.StorageKey == upload.StorageKey)).Select(upload => upload.Size);
        UnsentTotal unsent = await (batch.IsSentAtOnce ? beingReceived : waiting.Concat(beingReceived)).GroupBy(_ => 1).Select(sizes => new UnsentTotal(sizes.Count(), sizes.Sum())).SingleOrDefaultAsync(cancellationToken);
        if (unsent.Count + files.Count > Attachment.MAX_UNSENT || unsent.Size + files.Sum(SizeOf) > files.Max(file => file.Limit) * Attachment.MAX_UNSENT_SIZE_LIMITS)
            throw new RefusedException(Refusal.TooManyUnsentFiles);
    }

    /// <summary>How many unsent files a person has, and their size together in bytes.</summary>
    private readonly record struct UnsentTotal(int Count, long Size);
}
