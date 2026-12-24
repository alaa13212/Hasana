using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Push;

/// <summary>Sends the notices that are due to Push devices, several at a time.</summary>
internal sealed class NoticeDeliveryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<NoticeDeliveryWorker> logger) : BackgroundService
{
    private const int MAX_AT_ONCE = 16;

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SendDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Notices could not be sent; retrying in {Interval}", POLL_INTERVAL);
            }

            await Task.Delay(POLL_INTERVAL, clock, stoppingToken);
        }
    }

    /// <summary>Sends the next deliveries that are due, each in its own service scope.</summary>
    internal async Task SendDueAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<long> due;
        await using (AsyncServiceScope scope = scopes.CreateAsyncScope())
            due = await scope.ServiceProvider.GetRequiredService<INoticeDeliveries>().ReadDueAsync(cancellationToken);

        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = MAX_AT_ONCE, CancellationToken = cancellationToken }, async (deliveryId, token) =>
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<INoticeDeliveries>().SendAsync(deliveryId, token);
        });
    }
}
