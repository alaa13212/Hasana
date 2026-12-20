using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>A hosted service that runs a check in its own service scope every quarter of an hour.</summary>
internal abstract class PeriodicWorkerBase(IServiceScopeFactory scopes, TimeProvider clock, ILogger logger) : BackgroundService
{
    private static readonly TimeSpan CHECK_INTERVAL = TimeSpan.FromMinutes(15);

    protected TimeProvider Clock { get; } = clock;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "{Worker} failed during its check.", GetType().Name);
            }

            await Task.Delay(CHECK_INTERVAL, Clock, stoppingToken);
        }
    }

    /// <summary>Runs the check once in its own service scope.</summary>
    internal async Task CheckOnceAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        await CheckAsync(scope.ServiceProvider, cancellationToken);
    }

    protected abstract Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken);
}
