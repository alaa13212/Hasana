using Hasana.Domain.Deletion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Deletion;

/// <summary>Purges what was deleted more than <see cref="DeletionRetention.DAYS" /> days ago, every night.</summary>
internal sealed class PurgeWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PurgeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan NIGHT_START = TimeSpan.FromHours(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(UntilNextNight(clock.GetUtcNow()), clock, stoppingToken);
            try
            {
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                IReadOnlyList<PurgeFailure> failures = await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(stoppingToken);
                foreach (PurgeFailure failure in failures)
                    logger.LogError(failure.Reason, "Purge worker could not remove the expired {Kind} with Id={Id}; it is tried again tomorrow.", failure.Kind, failure.Id);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Purge worker failed to remove what was deleted more than {Days} days ago.", DeletionRetention.DAYS);
            }
        }
    }

    /// <summary>How long from <paramref name="now" /> until the next time the clock reads <see cref="NIGHT_START" /> in UTC.</summary>
    private static TimeSpan UntilNextNight(DateTimeOffset now)
    {
        DateTimeOffset next = now.UtcDateTime.Date + NIGHT_START;
        return next > now ? next - now : next.AddDays(1) - now;
    }
}
