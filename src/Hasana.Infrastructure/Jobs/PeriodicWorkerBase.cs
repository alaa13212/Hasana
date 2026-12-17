using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>A hosted service that runs a check in its own service scope every quarter of an hour.</summary>
internal abstract class PeriodicWorkerBase(IServiceScopeFactory scopes, TimeProvider clock, ILogger logger) : BackgroundService
{
    private static readonly TimeSpan CHECK_INTERVAL = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                await CheckAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "{Worker} failed during its check.", GetType().Name);
            }

            await Task.Delay(CHECK_INTERVAL, clock, stoppingToken);
        }
    }

    protected abstract Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken);
}
