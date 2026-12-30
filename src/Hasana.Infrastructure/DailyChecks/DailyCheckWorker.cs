using Hasana.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>Posts the reports of Daily checks when their time comes, several at a time.</summary>
internal sealed class DailyCheckWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DailyCheckWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    private const int MAX_AT_ONCE = 8;

    protected override TimeSpan Interval { get; } = TimeSpan.FromSeconds(10);

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        IReadOnlyList<long> due = await services.GetRequiredService<IDailyCheckRuns>().ReadDueAsync(cancellationToken);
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
