using System.Data.Common;
using Hasana.Application.LiveUpdates;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Tells everyone watching a live-update item that a save changed it once the change has committed.</summary>
internal sealed class ChangePublishingInterceptor(ILiveReach reach) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private IReadOnlyList<PendingChange> _pending = [];

    public static ChangePublishingInterceptor Create(IServiceProvider provider) =>
        new(provider.GetRequiredService<ILiveReach>());

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _pending = reach.CaptureSave((HasanaDbContext)eventData.Context!);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (_pending.Count == 0)
            return result;

        IReadOnlyList<PendingChange> pending = _pending;
        _pending = [];
        HasanaDbContext db = (HasanaDbContext)eventData.Context!;
        IReadOnlyList<LiveItem> items = await reach.ResolveSaveAsync(db, pending, cancellationToken);
        reach.Record(db, items);
        return result;
    }

    public ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        reach.Clear();
        return ValueTask.FromResult(result);
    }

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        reach.PublishCommitted();
        return Task.CompletedTask;
    }

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        reach.Clear();
        return Task.CompletedTask;
    }

    public Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        reach.Clear();
        return Task.CompletedTask;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _pending = [];
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
