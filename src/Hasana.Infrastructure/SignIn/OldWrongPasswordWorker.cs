using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Removes the counts of wrong passwords whose last one is older than <see cref="WrongPasswordCount.KEPT_FOR" />.</summary>
internal sealed class OldWrongPasswordWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OldWrongPasswordWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        DateTimeOffset since = Clock.GetUtcNow() - WrongPasswordCount.KEPT_FOR;
        await services.GetRequiredService<HasanaDbContext>().WrongPasswordCounts.Where(count => count.LastTriedAt < since).ExecuteDeleteAsync(cancellationToken);
    }
}
