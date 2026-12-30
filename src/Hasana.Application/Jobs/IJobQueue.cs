namespace Hasana.Application.Jobs;

/// <summary>The database queue of background jobs that workers run.</summary>
public interface IJobQueue
{
    Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull;

    /// <summary>Queues a job with whatever is saved next.</summary>
    void EnqueueOnSave<TJob>(TJob job) where TJob : notnull;

    /// <summary>Queues each of <paramref name="queued" />, saving them all at once.</summary>
    Task EnqueueAllAsync<TJob>(IEnumerable<TJob> queued, CancellationToken cancellationToken) where TJob : notnull;

    /// <summary>Queues a job no worker runs before <paramref name="runAt" />, saving it with whatever else is waiting to be saved.</summary>
    Task EnqueueAtAsync<TJob>(TJob job, DateTimeOffset runAt, CancellationToken cancellationToken) where TJob : notnull;
}
