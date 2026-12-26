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

/// <summary>Removes, with their files, the Text pictures whose own texts have not shown them for <see cref="DeletionRetention.DAYS" /> days, and keeps one that another text shows for as long again.</summary>
internal sealed class LeftTextPictureWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LeftTextPictureWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    /// <summary>How many pictures are looked for in the texts at a time.</summary>
    private const int PAGE_SIZE = 500;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        ITextPictures pictures = services.GetRequiredService<ITextPictures>();
        ITaskRemoval removal = services.GetRequiredService<ITaskRemoval>();
        DateTimeOffset cutOff = DeletionRetention.CutOff(Clock.GetUtcNow());
        IQueryable<Attachment> left = services.GetRequiredService<HasanaDbContext>().Attachments.IgnoreQueryFilters().Where(picture => picture.IsTextPicture && picture.LeftTextAt <= cutOff);
        await ForEachPageAsync(async after => await left.Select(picture => picture.Id).Where(id => id > after).OrderBy(id => id).Take(PAGE_SIZE).ToArrayAsync(cancellationToken), async page =>
        {
            IReadOnlySet<long> shownIds = await pictures.FindShownAsync(page, cancellationToken);
            foreach (long id in page)
                await changes.ChangeTogetherAsync(() => shownIds.Contains(id) ? KeepAsync(id) : RemoveAsync(id), cancellationToken);

            return page.Length == PAGE_SIZE ? page[^1] : null;
        });

        Task KeepAsync(long id)
        {
            DateTimeOffset now = Clock.GetUtcNow();
            return changes.UpdateInBulkAsync(new BulkUpdate<Attachment>(left.Where(picture => picture.Id == id), setters => setters.SetProperty(picture => picture.LeftTextAt, now), []), cancellationToken);
        }

        async Task RemoveAsync(long id)
        {
            IQueryable<Attachment> rows = left.Where(picture => picture.Id == id);
            string[] keys = await rows.Select(picture => picture.StorageKey!).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(rows, [], cancellationToken);
            await removal.ReleaseAsync(keys, cancellationToken);
        }
    }
}
