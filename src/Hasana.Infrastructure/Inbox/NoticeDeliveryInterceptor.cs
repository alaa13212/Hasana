using System.Data.Common;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Delivers the notices of a change with it: just before its transaction commits, or with its one save when it has none.</summary>
internal sealed class NoticeDeliveryInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context!.Database.CurrentTransaction is null && await eventData.Scoped<IGatheredNotices>().DeliverAsync(cancellationToken))
            eventData.Context.ChangeTracker.DetectChanges();

        return result;
    }

    public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (await eventData.Scoped<IGatheredNotices>().DeliverAsync(cancellationToken))
            await eventData.Context!.SaveChangesAsync(cancellationToken);

        return result;
    }
}
