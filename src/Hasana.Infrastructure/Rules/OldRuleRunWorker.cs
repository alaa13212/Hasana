using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>Removes the runs of Rules that are older than <see cref="RuleRun.DAYS_KEPT" /> days.</summary>
internal sealed class OldRuleRunWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OldRuleRunWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        DateTimeOffset since = RuleRun.KeptSince(Clock.GetUtcNow());
        await services.GetRequiredService<HasanaDbContext>().RuleRuns.Where(run => run.At < since).ExecuteDeleteAsync(cancellationToken);
    }
}
