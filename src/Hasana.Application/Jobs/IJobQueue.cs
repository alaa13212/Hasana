namespace Hasana.Application.Jobs;

public interface IJobQueue
{
    /// <summary>
    ///     Queues a job in the database for a worker to run with its <see cref="IJobHandler{TJob}" />. The job survives
    ///     restarts and runs once a process in the worker role is up.
    /// </summary>
    Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull;
}
