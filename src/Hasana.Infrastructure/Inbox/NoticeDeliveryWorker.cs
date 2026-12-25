using Hasana.Domain.Inbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Sends the notices that are due, several at a time, each Notice channel's apart from the others'.</summary>
internal sealed class NoticeDeliveryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<NoticeDeliveryWorker> logger) : BackgroundService
{
    private const int MAX_AT_ONCE = 16;

    /// <summary>The most rounds of one channel that may be sending at the same time.</summary>
    private const int MAX_ROUNDS = 8;

    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(1);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(Enum.GetValues<NoticeChannel>().Select(channel => KeepSendingAsync(channel, stoppingToken)));

    /// <summary>Sends the next deliveries of every channel that are due, each in its own service scope.</summary>
    internal Task SendDueAsync(CancellationToken cancellationToken) => Task.WhenAll(Enum.GetValues<NoticeChannel>().Select(channel => SendDueAsync(channel, cancellationToken)));

    /// <summary>Starts a round of <paramref name="channel" /> at each interval until stopped, whether or not the earlier ones are done.</summary>
    private async Task KeepSendingAsync(NoticeChannel channel, CancellationToken stoppingToken)
    {
        List<Task> rounds = [];
        try
        {
            while (true)
            {
                rounds.RemoveAll(round => round.IsCompleted);
                if (rounds.Count < MAX_ROUNDS)
                    rounds.Add(TrySendDueAsync(channel, stoppingToken));

                await Task.Delay(POLL_INTERVAL, clock, stoppingToken);
            }
        }
        finally
        {
            await Task.WhenAll(rounds);
        }
    }

    private async Task TrySendDueAsync(NoticeChannel channel, CancellationToken cancellationToken)
    {
        try
        {
            await SendDueAsync(channel, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Notices could not be sent through {Channel}; retrying in {Interval}", channel, POLL_INTERVAL);
        }
    }

    private async Task SendDueAsync(NoticeChannel channel, CancellationToken cancellationToken)
    {
        IReadOnlyList<long> due;
        await using (AsyncServiceScope scope = scopes.CreateAsyncScope())
            due = await scope.ServiceProvider.GetRequiredService<INoticeDeliveries>().ReadDueAsync(channel, cancellationToken);

        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = MAX_AT_ONCE, CancellationToken = cancellationToken }, async (deliveryId, token) =>
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<INoticeDeliveries>().SendAsync(deliveryId, token);
        });
    }
}
