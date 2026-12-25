using Hasana.Demo.Stores;

namespace Hasana.Demo.Site;

/// <summary>Stops the site once something is asked of its data, which is done as it starts again.</summary>
internal sealed class DemoRequestWatcher(DemoSettings settings, IHostApplicationLifetime lifetime, TimeProvider clock, ILogger<DemoRequestWatcher> logger) : BackgroundService
{
    private static readonly TimeSpan CHECK_INTERVAL = TimeSpan.FromSeconds(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DemoRequests requests = new(settings);
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(CHECK_INTERVAL, clock, stoppingToken);
            try
            {
                if (!await requests.HasAnyAsync(stoppingToken))
                    continue;

                logger.LogInformation("Demo restarts to do what was asked of its data");
                lifetime.StopApplication();
                return;
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Demo could not read what was asked of its data; retrying in {Interval}", CHECK_INTERVAL);
            }
        }
    }
}
