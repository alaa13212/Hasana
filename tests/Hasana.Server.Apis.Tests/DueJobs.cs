using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs the due jobs of <paramref name="types" /> on the server with <paramref name="services" />, without moving its clock.</summary>
internal sealed class DueJobs(IServiceProvider services, params string[] types) : IDisposable
{
    /// <summary>The longest a job that the server's own worker claimed takes to end.</summary>
    private static readonly TimeSpan CLAIMED_TIMEOUT = TimeSpan.FromMinutes(2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly JobLane _lane = new(types, false);
    private readonly JobWorker _worker = ActivatorUtilities.CreateInstance<JobWorker>(services);

    /// <summary>Runs the next due job, or waits for one the server's own worker claimed to end; false when there is neither.</summary>
    public async Task<bool> TryRunNextAsync()
    {
        if (await _worker.TryRunNextAsync(_lane, Ct))
            return true;

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        IQueryable<Job> running = db.Jobs.AsNoTracking().Where(job => types.Contains(job.Type) && job.FailedAt == null && job.LeasedUntil != null);
        if (await running.FirstOrDefaultAsync(Ct) is not { } claimed)
            return false;

        long started = TimeProvider.System.GetTimestamp();
        while (await running.AnyAsync(job => job.Id == claimed.Id, Ct))
        {
            Assert.True(TimeProvider.System.GetElapsedTime(started) < CLAIMED_TIMEOUT, $"The server's worker did not end job {claimed.Id} {claimed.Type}, attempt {claimed.Attempts}: {claimed.LastError}");
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        return true;
    }

    public void Dispose() => _worker.Dispose();
}
