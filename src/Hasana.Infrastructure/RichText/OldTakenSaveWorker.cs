using Hasana.Domain.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.RichText;

/// <summary>Removes the records of editors' last saves that are older than <see cref="TakenSave.KEPT_FOR" />.</summary>
internal sealed class OldTakenSaveWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OldTakenSaveWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        DateTimeOffset since = Clock.GetUtcNow() - TakenSave.KEPT_FOR;
        await services.GetRequiredService<HasanaDbContext>().TakenSaves.Where(taken => taken.TakenAt < since).ExecuteDeleteAsync(cancellationToken);
    }
}
