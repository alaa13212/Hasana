using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonPictureContentService(HasanaDbContext db, IAttachmentStorage storage) : IPersonPictureContentService
{
    public async Task<Stream?> OpenAsync(PersonPictureCopy copy, CancellationToken cancellationToken)
    {
        string? key = await db.PersonPictures.Where(PersonPicture.IS_SHOWN).Where(picture => picture.Id == copy.Id).Select(picture => picture.Key).SingleOrDefaultAsync(cancellationToken);
        return key is null ? null : await storage.OpenAsync(copy.Size == PersonPictureSize.Small ? key.ToSmallCopyKey() : key, cancellationToken);
    }
}
