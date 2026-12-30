using System.Data.Common;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Settles Inbox items with the change that deals with them, just before its transaction commits.</summary>
internal sealed class InboxSettlingInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context!.Database.CurrentTransaction is not null)
            eventData.Scoped<IInboxSettling>().Note();

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        eventData.Scoped<IInboxSettling>().Forget();
        return ValueTask.FromResult(result);
    }

    public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (await eventData.Scoped<IInboxSettling>().SettleNotedAsync(cancellationToken))
            await eventData.Context!.SaveChangesAsync(cancellationToken);

        return result;
    }

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        eventData.Scoped<IInboxSettling>().Forget();
        return Task.CompletedTask;
    }
}
