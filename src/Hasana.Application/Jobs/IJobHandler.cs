namespace Hasana.Application.Jobs;

/// <summary>
///     Runs one kind of queued job. Database changes the handler saves commit together with the job leaving the queue;
///     a handler that throws is retried later.
/// </summary>
public interface IJobHandler<in TJob>
{
    Task HandleAsync(TJob job, CancellationToken cancellationToken);
}
