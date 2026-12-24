using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Delivers the notices of a change with it: just before its transaction commits, or with its one save when it has none.</summary>
internal sealed class NoticeDeliveryInterceptor(Func<IGatheredNotices> notices) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    public static NoticeDeliveryInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<IGatheredNotices>);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context!.Database.CurrentTransaction is null)
            await notices().DeliverAsync(cancellationToken);

        return result;
    }

    public async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (await notices().DeliverAsync(cancellationToken))
            await eventData.Context!.SaveChangesAsync(cancellationToken);

        return result;
    }
}
