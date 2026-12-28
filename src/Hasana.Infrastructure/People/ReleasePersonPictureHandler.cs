using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

/// <summary>Drops the files of a Person picture that was replaced or removed, or never saved.</summary>
internal sealed class ReleasePersonPictureHandler(HasanaDbContext db, IAttachmentStorage storage) : IJobHandler<ReleasePersonPicture>
{
    public async Task HandleAsync(ReleasePersonPicture job, CancellationToken cancellationToken)
    {
        if (await db.PersonPictures.AnyAsync(picture => picture.Key == job.Key, cancellationToken))
            return;

        await storage.DeleteAsync(job.Key.ToSmallCopyKey(), cancellationToken);
        await storage.DeleteAsync(job.Key, cancellationToken);
    }
}
