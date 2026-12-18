using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>Claims due jobs for a worker for a limited time and records how each claimed job ended.</summary>
internal sealed class JobLeases(HasanaDbContext db, TimeProvider clock, ILogger<JobLeases> logger) : IJobLeases
{
    public const int MAX_ATTEMPTS = 5;
    public static readonly TimeSpan LEASE = TimeSpan.FromMinutes(5);

    /// <summary>The next due job of the lane, now claimed by this worker, or null when none is due.</summary>
    public async Task<Job?> ClaimNextAsync(JobLane lane, CancellationToken cancellationToken)
    {
        while (true)
        {
            DateTimeOffset now = clock.GetUtcNow();
            Job? due = await db.Jobs
                .AsNoTracking()
                .Where(job => lane.Types.Contains(job.Type) != lane.IsExcluding)
                .Where(job => job.FailedAt == null && job.RunAt <= now && (job.LeasedUntil == null || job.LeasedUntil <= now))
                .OrderBy(job => job.RunAt)
                .ThenBy(job => job.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (due is null)
                return null;

            if (due.Attempts >= MAX_ATTEMPTS)
            {
                await GiveUpOnAbandonedAsync(due, now, cancellationToken);
                continue;
            }

            int claimed = await Unchanged(due).ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.Attempts, due.Attempts + 1)
                .SetProperty(job => job.LeasedUntil, now + LEASE), cancellationToken);
            if (claimed == 0)
                continue;

            due.Attempts++;
            due.LeasedUntil = now + LEASE;
            return due;
        }
    }

    public Task RenewAsync(Job claimed)
    {
        claimed.LeasedUntil = clock.GetUtcNow() + LEASE;
        DateTimeOffset until = claimed.LeasedUntil.Value;
        return Unchanged(claimed).ExecuteUpdateAsync(setters => setters.SetProperty(job => job.LeasedUntil, until), CancellationToken.None);
    }

    /// <summary>Removes a claimed job that succeeded.</summary>
    public Task CompleteAsync(Job claimed) =>
        db.Jobs.Where(job => job.Id == claimed.Id).ExecuteDeleteAsync(CancellationToken.None);

    /// <summary>Schedules a retry of a claimed job that threw, or marks it failed on its last attempt.</summary>
    public Task RecordFailureAsync(Job claimed, Exception exception)
    {
        DateTimeOffset now = clock.GetUtcNow();
        bool hasRunOutOfAttempts = claimed.Attempts >= MAX_ATTEMPTS;
        return Unchanged(claimed).ExecuteUpdateAsync(setters => setters
            .SetProperty(job => job.LeasedUntil, (DateTimeOffset?)null)
            .SetProperty(job => job.LastError, exception.ToString())
            .SetProperty(job => job.RunAt, now + RetryDelay(claimed.Attempts))
            .SetProperty(job => job.FailedAt, hasRunOutOfAttempts ? now : null), CancellationToken.None);
    }

    /// <summary>Returns a claimed job that this worker stopped running to the queue, uncounted.</summary>
    public Task ReleaseAsync(Job claimed) =>
        Unchanged(claimed).ExecuteUpdateAsync(setters => setters
            .SetProperty(job => job.Attempts, claimed.Attempts - 1)
            .SetProperty(job => job.LeasedUntil, (DateTimeOffset?)null), CancellationToken.None);

    /// <summary>The wait before a job that failed its attempt number <paramref name="attempts" /> runs again.</summary>
    public static TimeSpan RetryDelay(int attempts) => TimeSpan.FromMinutes(attempts * attempts);

    private async Task GiveUpOnAbandonedAsync(Job abandoned, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int updated = await Unchanged(abandoned).ExecuteUpdateAsync(setters => setters
            .SetProperty(job => job.LastError, "The worker stopped during the last attempt.")
            .SetProperty(job => job.FailedAt, now), cancellationToken);
        if (updated == 0)
            return;

        logger.LogError("Job {JobId} of type {JobType} failed: its worker stopped during attempt {Attempt} of {MaxAttempts}",
            abandoned.Id, abandoned.Type, abandoned.Attempts, MAX_ATTEMPTS);
    }

    /// <summary>The job, while no other worker has claimed it since it was read.</summary>
    private IQueryable<Job> Unchanged(Job read) =>
        db.Jobs.Where(job => job.Id == read.Id && job.Attempts == read.Attempts);
}
