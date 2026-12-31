using Hasana.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Posts the reports of Daily checks when their time comes, several at a time.</summary>
internal sealed class DailyCheckWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DailyCheckWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    private const int MAX_AT_ONCE = 8;

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(10);

    protected override TimeSpan CheckInterval => POLL_INTERVAL;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        IDailyCheckRuns runs = services.GetRequiredService<IDailyCheckRuns>();
        await services.GetRequiredService<IDailyCheckDays>().DropPassedSkipDatesAsync(cancellationToken);
        await runs.DropUnfinishedAsync(cancellationToken);
        IReadOnlyList<long> due = await runs.ReadDueAsync(cancellationToken);
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = MAX_AT_ONCE, CancellationToken = cancellationToken }, async (checkId, token) =>
        {
            await using AsyncServiceScope scope = Scopes.CreateAsyncScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<IDailyCheckRuns>().RunAsync(checkId, token);
            }
            catch (Exception exception) when (!token.IsCancellationRequested)
            {
                logger.LogError(exception, "The report of DailyCheckId={DailyCheckId} could not be made.", checkId);
            }
        });
    }
}
