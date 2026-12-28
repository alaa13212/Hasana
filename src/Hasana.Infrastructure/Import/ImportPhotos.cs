using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportPhotos(HasanaDbContext db, IJobQueue jobs) : IImportPhotos
{
    public async Task BringInAsync(CancellationToken cancellationToken)
    {
        IQueryable<RawItem> photos = db.RawItems.Where(item => item.Kind == RawItemKind.Photo && item.IsStored);
        List<string> gids = await db.AsanaUsers.Where(user => (user.PersonId != null || user.Email == null) && photos.Any(photo => photo.Gid == user.Gid))
            .OrderBy(user => user.Id).Select(user => user.Gid).ToListAsync(cancellationToken);
        foreach (string gid in gids)
            await jobs.EnqueueAsync(new KeepAsanaPhoto(gid), cancellationToken);
    }
}
