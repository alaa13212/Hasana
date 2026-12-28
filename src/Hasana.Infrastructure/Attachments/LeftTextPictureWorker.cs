using Hasana.Domain.Attachments;
using Hasana.Domain.Deletion;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

/// <summary>
///     Removes, with their files, the Text pictures no saved text has shown within <see cref="Attachment.UNSENT_LIFETIME" />, and those a text has shown but their own texts have not for
///     <see cref="DeletionRetention.DAYS" /> days. One that another text or a draft shows then is kept, and looked at again after as long.
/// </summary>
internal sealed class LeftTextPictureWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LeftTextPictureWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    /// <summary>How many pictures are looked for in the texts at a time.</summary>
    private const int PAGE_SIZE = 500;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        ITextPictures pictures = services.GetRequiredService<ITextPictures>();
        ITaskRemoval removal = services.GetRequiredService<ITaskRemoval>();
        DateTimeOffset now = Clock.GetUtcNow();
        DateTimeOffset cutOff = DeletionRetention.CutOff(now);
        DateTimeOffset unsentCutOff = now - Attachment.UNSENT_LIFETIME;
        IQueryable<Attachment> left = services.GetRequiredService<HasanaDbContext>().Attachments.IgnoreQueryFilters().Where(picture => picture.IsTextPicture && picture.LeftTextAt <= unsentCutOff)
            .Where(Attachment.IS_PICTURE_NEVER_SHOWN.Or(picture => picture.LeftTextAt <= cutOff));
        await ForEachPageAsync(async after => await left.Select(picture => picture.Id).Where(id => id > after).OrderBy(id => id).Take(PAGE_SIZE).ToArrayAsync(cancellationToken), async page =>
        {
            if (page.Length > 0)
                await changes.ChangeTogetherAsync(() => CleanAsync(page), cancellationToken);

            return page.Length == PAGE_SIZE ? page[^1] : null;
        });

        async Task CleanAsync(long[] ids)
        {
            (long[] inTexts, long[] inDrafts) = await pictures.HoldAndFindShownAsync(ids, cancellationToken);
            long[] shown = [.. inTexts, .. inDrafts];
            IQueryable<Attachment> held = left.Where(picture => ids.Contains(picture.Id));
            await changes.UpdateInBulkAsync(new BulkUpdate<Attachment>(held.Where(picture => shown.Contains(picture.Id)),
                setters => setters.SetProperty(picture => picture.LeftTextAt, now).SetProperty(picture => picture.HasBeenShown, picture => picture.HasBeenShown || inTexts.Contains(picture.Id)), []), cancellationToken);
            IQueryable<Attachment> unshown = held.Where(picture => !shown.Contains(picture.Id));
            string[] keys = await unshown.Select(picture => picture.StorageKey!).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(unshown, [], cancellationToken);
            await removal.ReleaseAsync(keys, cancellationToken);
        }
    }
}
