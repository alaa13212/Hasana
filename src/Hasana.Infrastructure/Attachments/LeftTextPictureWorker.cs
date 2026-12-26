using Hasana.Domain.Attachments;
using Hasana.Domain.Deletion;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Removes, with their files, the Text pictures that no text has shown for <see cref="DeletionRetention.DAYS" /> days.</summary>
internal sealed class LeftTextPictureWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LeftTextPictureWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        ITaskRemoval removal = services.GetRequiredService<ITaskRemoval>();
        DateTimeOffset cutOff = DeletionRetention.CutOff(Clock.GetUtcNow());
        IQueryable<Attachment> left = services.GetRequiredService<HasanaDbContext>().Attachments.IgnoreQueryFilters().Where(picture => picture.IsTextPicture && picture.LeftTextAt <= cutOff);
        await ForEachIdAsync(left.Select(picture => picture.Id), id => changes.ChangeTogetherAsync(async () =>
        {
            IQueryable<Attachment> rows = left.Where(picture => picture.Id == id);
            string[] keys = await rows.Select(picture => picture.StorageKey!).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(rows, [], cancellationToken);
            await removal.ReleaseAsync(keys, cancellationToken);
        }, cancellationToken), cancellationToken);
    }
}
