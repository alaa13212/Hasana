using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Forms;

/// <summary>Removes the sendings of Outside requests, with their connections' addresses, after <see cref="OutsideSending.KEPT_FOR" />, those of people signed in after <see cref="CountedSending.KEPT_FOR" />, and the used sums <see cref="UsedSum.KEPT_PAST_EXPIRY" /> after they are too old to be answered.</summary>
internal sealed class OldSendingWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OldSendingWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        DateTimeOffset now = Clock.GetUtcNow();
        DateTimeOffset since = now - OutsideSending.KEPT_FOR;
        await db.OutsideSendings.Where(sending => sending.At <= since).ExecuteDeleteAsync(cancellationToken);
        DateTimeOffset countedSince = now - CountedSending.KEPT_FOR;
        await db.CountedSendings.Where(sending => sending.At <= countedSince).ExecuteDeleteAsync(cancellationToken);
        DateTimeOffset expiredBy = now - UsedSum.KEPT_PAST_EXPIRY;
        await db.UsedSums.Where(sum => sum.ExpiresAt <= expiredBy).ExecuteDeleteAsync(cancellationToken);
    }
}
