using System.Security.Cryptography;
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
        string? key = await db.RawItems.Where(item => item.Kind == RawItemKind.Photo && item.Gid == job.Gid && item.IsStored)
            .OrderByDescending(item => item.Round).ThenByDescending(item => item.Id).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);
        if (key is null || await people.FindAsync(new AsanaPerson(job.Gid, null), cancellationToken) is not { } personId)
            return;

        if (await clock.AskStorageAsync(token => ReadAsync(key, token), cancellationToken) is not { } content)
        {
            logger.LogWarning("Asana import: a photo is too large, so the person goes without it. User={Gid} PersonId={PersonId}", job.Gid, personId);
            return;
        }

        string hash = Convert.ToHexStringLower(SHA256.HashData(content));
        if (await db.AsanaUsers.AnyAsync(user => user.Gid == job.Gid && user.PhotoHash == hash, cancellationToken)
            && await db.PersonPictures.AnyAsync(picture => picture.PersonId == personId && picture.Source == PersonPictureSource.Asana, cancellationToken))
            return;

        try
        {
            await pictures.KeepAsync(new NewPersonPicture(personId, PersonPictureSource.Asana, content), cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogWarning("Asana import: a photo cannot be used, so the person goes without it. User={Gid} PersonId={PersonId} Refusal={Refusal}", job.Gid, personId, refused.Reason);
            return;
        }

        await db.AsanaUsers.Where(user => user.Gid == job.Gid).ExecuteUpdateAsync(set => set.SetProperty(user => user.PhotoHash, hash), cancellationToken);
    }

    /// <summary>The photo stored under <paramref name="key" />; null when it is larger than a Person picture may be.</summary>
    private async Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using Stream photo = await storage.OpenAsync(key, cancellationToken) ?? throw new InvalidOperationException($"The photo {key} is not in storage.");
        return await photo.ReadWithinAsync(PersonPictureForm.SIZE_LIMIT, cancellationToken);
    }
}
