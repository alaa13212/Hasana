using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Domain;
using Hasana.Domain.Attachments;
using Hasana.Domain.Deletion;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What restoring, purging and finding expired ones do alike for deleted Forms and templates, which files are uploaded to.</summary>
/// <typeparam name="TItem">The Forms, Task templates or project templates.</typeparam>
internal abstract class FilingDeletionsBase<TItem>(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal) where TItem : DeletableBase, INamed
{
    protected HasanaDbContext Db { get; } = db;

    protected IWorkChanges Changes { get; } = changes;

    /// <summary>Every deleted item of the kind.</summary>
    protected IQueryable<TItem> Deleted => Db.Set<TItem>().IgnoreQueryFilters().Where(item => item.DeletedAt != null);

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        bool isFound = false;
        await HoldAsync(id, async () =>
        {
            TItem? item = await Deleted.SingleOrDefaultAsync(deleted => deleted.Id == id, cancellationToken);
            isFound = item is not null;
            if (item is not null)
                await BringBackAsync(item, cancellationToken);
        }, cancellationToken);
        if (!isFound)
            throw new RefusedException(Refusal.UnknownDeletedItem);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        bool isPurged = false;
        await HoldAsync(id, async () =>
        {
            IQueryable<TItem> rows = Deleted.Where(item => item.Id == id && (target.OlderThan == null || item.DeletedAt <= target.OlderThan));
            isPurged = await rows.AnyAsync(cancellationToken);
            if (!isPurged)
                return;

            await KeepNamesAsync(rows, cancellationToken);
            await removal.ReleaseAsync(await Db.Attachments.IgnoreQueryFilters().Where(IsFileOf(id)).Where(file => file.StorageKey != null).Select(file => file.StorageKey!).ToArrayAsync(cancellationToken), cancellationToken);
            await Changes.DeleteInBulkAsync(rows, [], cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await Deleted.Where(item => item.DeletedAt <= cutOff).Select(item => item.Id).ToListAsync(cancellationToken);

    /// <summary>Runs <paramref name="decide" /> while what the item with <paramref name="id" /> belongs to is held; may run nothing when there is no such item.</summary>
    protected abstract Task HoldAsync(long id, Func<Task> decide, CancellationToken cancellationToken);

    /// <summary>Restores <paramref name="item" />; refuses with <see cref="Refusal.DeletedWithin" /> while what it belongs to is deleted.</summary>
    protected abstract Task BringBackAsync(TItem item, CancellationToken cancellationToken);

    /// <summary>Whether a file belongs to the item with <paramref name="id" />.</summary>
    protected abstract Expression<Func<Attachment, bool>> IsFileOf(long id);

    /// <summary>Keeps the names that others show of the items of <paramref name="rows" />, which are about to be purged.</summary>
    protected virtual Task KeepNamesAsync(IQueryable<TItem> rows, CancellationToken cancellationToken) => Task.CompletedTask;
}
