using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>Makes a Person picture of an Asana user's photo in the Raw crawl, unless the person has one of the same photo or the file cannot be used.</summary>
internal sealed class KeepAsanaPhotoHandler(HasanaDbContext db, IAttachmentStorage storage, IImportPeople people, IPersonPictures pictures, TimeProvider clock, ILogger<KeepAsanaPhotoHandler> logger) : IJobHandler<KeepAsanaPhoto>
{
    public async Task HandleAsync(KeepAsanaPhoto job, CancellationToken cancellationToken)
    {
        while (await FindKeyAsync(job.Gid, cancellationToken) is { } key)
        {
            if (await TryGiveAsync(job.Gid, key, cancellationToken))
                return;
        }
    }

    /// <summary>The key of the photo the Raw crawl now holds of the user; null when it holds none.</summary>
    private Task<string?> FindKeyAsync(string gid, CancellationToken cancellationToken) => db.RawItems.Where(item => item.Kind == RawItemKind.Photo && item.Gid == gid && item.IsStored)
        .OrderByDescending(item => item.Round).ThenByDescending(item => item.Id).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Gives the photo under <paramref name="key" /> to the person the user is, if there is one and they can use it; false when the Raw crawl held another photo of them by then.</summary>
    private async Task<bool> TryGiveAsync(string gid, string key, CancellationToken cancellationToken)
    {
        if (await people.FindAsync(new AsanaPerson(gid, null), cancellationToken) is not { } personId)
            return true;

        if (await clock.AskStorageAsync(token => ReadAsync(key, token), cancellationToken) is not { } content)
        {
            logger.LogWarning("Asana import: a photo is too large, so the person goes without it. User={Gid} PersonId={PersonId}", gid, personId);
            return true;
        }

        string hash = TokenHashes.OfContent(content);
        bool isGiven = false;
        await db.ChangeHoldingPersonAsync(personId, async () => isGiven = await db.AsanaUsers.AnyAsync(user => user.Gid == gid && user.PhotoHash == hash, cancellationToken)
            && await db.PersonPictures.AnyAsync(picture => picture.PersonId == personId && picture.Source == PersonPictureSource.Asana, cancellationToken));
        if (isGiven)
            return true;

        try
        {
            return await pictures.KeepIfAsync(new NewPersonPicture(personId, PersonPictureSource.Asana, content), async () =>
            {
                if (await FindKeyAsync(gid, cancellationToken) != key)
                    return false;

                await db.AsanaUsers.Where(user => user.Gid == gid).ExecuteUpdateAsync(set => set.SetProperty(user => user.PhotoHash, hash), cancellationToken);
                return true;
            }, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogWarning("Asana import: a photo cannot be used, so the person goes without it. User={Gid} PersonId={PersonId} Refusal={Refusal}", gid, personId, refused.Reason);
            return true;
        }
    }

    /// <summary>The photo stored under <paramref name="key" />; null when it is larger than a Person picture may be.</summary>
    private async Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using Stream photo = await storage.OpenAsync(key, cancellationToken) ?? throw new InvalidOperationException($"The photo {key} is not in storage.");
        return await photo.ReadWithinAsync(PersonPictureForm.SIZE_LIMIT, cancellationToken);
    }
}
