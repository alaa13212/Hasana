using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Branding;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.People;

internal sealed class PersonPictures(HasanaDbContext db, IAttachmentStorage storage, ISquareCopyMaker maker, IJobQueue jobs, TimeProvider clock, ILogger<PersonPictures> logger) : IPersonPictures
{
    /// <summary>The side of the large copy, in pixels.</summary>
    private const int LARGE_SIDE = 256;

    /// <summary>The side of the small copy, in pixels.</summary>
    private const int SMALL_SIDE = 96;

    /// <summary>The longest reading a file takes.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>How long stored copies wait for their picture to be saved.</summary>
    private static readonly TimeSpan UPLOAD_LIFETIME = TimeSpan.FromHours(1);

    public async Task KeepAsync(NewPersonPicture picture, CancellationToken cancellationToken)
    {
        IReadOnlyList<byte[]> copies = MakeCopies(picture, cancellationToken);
        string key = StorageKeyExtensions.NewStorageKey();
        await jobs.EnqueueAtAsync(new ReleasePersonPicture(key), clock.GetUtcNow() + UPLOAD_LIFETIME, cancellationToken);
        await StoreAsync(key, copies[0], cancellationToken);
        await StoreAsync(key.ToSmallCopyKey(), copies[1], cancellationToken);
        await db.ChangeHoldingPersonAsync(picture.PersonId, async () =>
        {
            await DropAsync(picture.PersonId, picture.Source, cancellationToken);
            db.PersonPictures.Add(new PersonPicture { PersonId = picture.PersonId, Source = picture.Source, Key = key });
            if (picture.Source == PersonPictureSource.Upload)
                await MarkRemovedAsync(picture.PersonId, false, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task RemoveAsync(long personId, CancellationToken cancellationToken)
    {
        if (!await db.PersonPictures.AnyAsync(picture => picture.PersonId == personId, cancellationToken))
            return;

        await DropAsync(personId, PersonPictureSource.Upload, cancellationToken);
        await MarkRemovedAsync(personId, true, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The large and the small copy of the file; refuses one that is too large or no picture.</summary>
    private IReadOnlyList<byte[]> MakeCopies(NewPersonPicture picture, CancellationToken cancellationToken)
    {
        if (picture.Content.Length > PersonPictureForm.SIZE_LIMIT)
            throw new RefusedException(Refusal.PersonPictureTooLarge);

        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(WORK_LIMIT);
        IReadOnlyList<byte[]>? copies = null;
        try
        {
            copies = maker.TryMake(picture.Content, [LARGE_SIDE, SMALL_SIDE], time.Token);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Person pictures: reading a file failed. PersonId={PersonId} Source={Source}", picture.PersonId, picture.Source);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return copies ?? throw new RefusedException(LogoFiles.IsSvg(picture.Content) ? Refusal.SvgPersonPicture : Refusal.InvalidPersonPicture);
    }

    private async Task StoreAsync(string key, byte[] copy, CancellationToken cancellationToken)
    {
        using MemoryStream content = new(copy, false);
        await clock.AskStorageAsync(token => storage.SaveAsync(key, content, token), cancellationToken);
    }

    /// <summary>Deletes the picture the person has from <paramref name="source" />, if any, and has its files go.</summary>
    private async Task DropAsync(long personId, PersonPictureSource source, CancellationToken cancellationToken)
    {
        if (await db.PersonPictures.SingleOrDefaultAsync(picture => picture.PersonId == personId && picture.Source == source, cancellationToken) is not { } dropped)
            return;

        db.PersonPictures.Remove(dropped);
        await jobs.EnqueueAsync(new ReleasePersonPicture(dropped.Key), cancellationToken);
    }

    private async Task MarkRemovedAsync(long personId, bool isRemoved, CancellationToken cancellationToken) =>
        (await db.People.SingleAsync(person => person.Id == personId, cancellationToken)).HasRemovedPicture = isRemoved;
}
