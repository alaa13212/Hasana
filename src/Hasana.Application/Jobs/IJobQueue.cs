namespace Hasana.Application.Jobs;

/// <summary>The database queue of background jobs that workers run.</summary>
public interface IJobQueue
{
    Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull;
}
