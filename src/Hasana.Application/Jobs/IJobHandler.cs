namespace Hasana.Application.Jobs;

/// <summary>Runs one type of queued job; the same job may run more than once.</summary>
public interface IJobHandler<in TJob>
{
    Task HandleAsync(TJob job, CancellationToken cancellationToken);
}
