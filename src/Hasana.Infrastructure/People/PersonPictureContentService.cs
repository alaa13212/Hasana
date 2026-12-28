using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonPictureContentService(HasanaDbContext db, ICurrentSession session, IAttachmentStorage storage) : IPersonPictureContentService
{
    public async Task<Stream?> OpenAsync(PersonPictureCopy copy, CancellationToken cancellationToken)
    {
        long? readerId = session.PersonId;
        IQueryable<PersonPicture> asked = db.PersonPictures.Where(picture => picture.Id == copy.Id);
        string? key = await asked.Where(picture => picture.PersonId == readerId).Union(asked.Where(PersonPicture.IS_SHOWN)).Select(picture => picture.Key).SingleOrDefaultAsync(cancellationToken);
        return key is null ? null : await storage.OpenAsync(copy.Size == PersonPictureSize.Small ? key.ToSmallCopyKey() : key, cancellationToken);
    }
}
