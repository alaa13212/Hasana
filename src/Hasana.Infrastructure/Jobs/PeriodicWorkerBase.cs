using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>A hosted service that runs a check in its own service scope every quarter of an hour, unless it names another time.</summary>
internal abstract class PeriodicWorkerBase(IServiceScopeFactory scopes, TimeProvider clock, ILogger logger) : BackgroundService
{
    /// <summary>How many ids <see cref="ForEachIdAsync" /> reads at a time.</summary>
    private const int PAGE_SIZE = 500;

    private static readonly TimeSpan CHECK_INTERVAL = TimeSpan.FromMinutes(15);

    protected TimeProvider Clock { get; } = clock;

    protected IServiceScopeFactory Scopes { get; } = scopes;

    /// <summary>How long it waits from the end of one check to the next.</summary>
    protected virtual TimeSpan CheckInterval => CHECK_INTERVAL;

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

            await Task.Delay(CheckInterval, Clock, stoppingToken);
        }
    }

    /// <summary>Runs the check once in its own service scope.</summary>
    internal async Task CheckOnceAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = Scopes.CreateAsyncScope();
        await CheckAsync(scope.ServiceProvider, cancellationToken);
    }

    /// <summary>Reads pages in id order, each after the id the one before ended on, until <paramref name="handle" /> gives no id to go on after.</summary>
    /// <param name="readAfter">Reads the page of rows after the given id.</param>
    /// <param name="handle">Handles one page and gives the id the next page starts after; null for the last page.</param>
    protected static async Task ForEachPageAsync<TPage>(Func<long, Task<TPage>> readAfter, Func<TPage, Task<long?>> handle)
    {
        for (long? after = 0; after is { } afterId;)
            after = await handle(await readAfter(afterId));
    }

    /// <summary>Runs <paramref name="each" /> on every id of <paramref name="ids" />, read a page at a time in id order.</summary>
    protected static Task ForEachIdAsync(IQueryable<long> ids, Func<long, Task> each, CancellationToken cancellationToken) =>
        ForEachPageAsync(async after => await ids.Where(id => id > after).OrderBy(id => id).Take(PAGE_SIZE).ToListAsync(cancellationToken), async page =>
        {
            foreach (long id in page)
                await each(id);

            return page.Count == PAGE_SIZE ? page[^1] : null;
        });

    protected abstract Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken);
}
