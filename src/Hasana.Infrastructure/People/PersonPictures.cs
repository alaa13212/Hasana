using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.People;

internal sealed class PersonPictures(HasanaDbContext db, IAttachmentStorage storage, ISquareCopyMaker maker, IJobQueue jobs, TimeProvider clock, ILogger<PersonPictures> logger) : IPersonPictures
{
    /// <summary>How long stored copies wait for their picture to be saved.</summary>
    private static readonly TimeSpan UPLOAD_LIFETIME = TimeSpan.FromHours(1);

    /// <summary>The one place there is to read a file in.</summary>
    private static readonly SemaphoreSlim READING = new(1, 1);

    public Task KeepAsync(NewPersonPicture picture, CancellationToken cancellationToken) => KeepIfAsync(picture, () => Task.FromResult(true), cancellationToken);

    public async Task<bool> KeepIfAsync(NewPersonPicture picture, Func<Task<bool>> decide, CancellationToken cancellationToken)
    {
        bool isKept = false;
        SquareCopies copies = await MakeCopiesAsync(picture, cancellationToken);
        string key = StorageKeyExtensions.NewStorageKey();
        await jobs.EnqueueAtAsync(new ReleasePersonPicture(key), clock.GetUtcNow() + UPLOAD_LIFETIME, cancellationToken);
        await StoreAsync(key, copies.Large, cancellationToken);
        await StoreAsync(key.ToSmallCopyKey(), copies.Small, cancellationToken);
        await db.ChangeHoldingPersonAsync(picture.PersonId, async () =>
        {
            isKept = await decide();
            if (!isKept)
                return;

            await DropAsync(picture.PersonId, picture.Source, cancellationToken);
            db.PersonPictures.Add(new PersonPicture { PersonId = picture.PersonId, Source = picture.Source, Key = key, FileHash = picture.FileHash });
            if (picture.Source == PersonPictureSource.Upload)
                (await FindAsync(picture.PersonId, cancellationToken)).PickPicture(picture.Source);

            await db.SaveChangesAsync(cancellationToken);
        });
        return isKept;
    }

    public async Task RemoveAsync(long personId, CancellationToken cancellationToken)
    {
        if (!await db.PersonPictures.AnyAsync(picture => picture.PersonId == personId, cancellationToken))
            return;

        await DropAsync(personId, PersonPictureSource.Upload, cancellationToken);
        (await FindAsync(personId, cancellationToken)).RemovePicture();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The copies of the file, made once no other file is being read; refuses one that is too large or no picture.</summary>
    private async Task<SquareCopies> MakeCopiesAsync(NewPersonPicture picture, CancellationToken cancellationToken)
    {
        if (picture.Content.Length > PersonPictureForm.SIZE_LIMIT)
            throw new RefusedException(Refusal.PersonPictureTooLarge);

        SquareCopies? copies;
        await READING.WaitAsync(cancellationToken);
        try
        {
            copies = PictureReader.TryInTime(token => maker.TryMake(picture.Content, token), (failure, isOutOfTime) =>
                logger.Log(failure is null ? LogLevel.Information : LogLevel.Warning, failure, "Person pictures: a file could not be read. PersonId={PersonId} Source={Source} IsOutOfTime={IsOutOfTime}", picture.PersonId, picture.Source, isOutOfTime), cancellationToken);
        }
        finally
        {
            READING.Release();
        }

        return copies ?? throw new RefusedException(SvgReader.IsSvg(picture.Content) ? Refusal.SvgPersonPicture : Refusal.InvalidPersonPicture);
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

    private Task<Person> FindAsync(long personId, CancellationToken cancellationToken) => db.People.SingleAsync(person => person.Id == personId, cancellationToken);
}
