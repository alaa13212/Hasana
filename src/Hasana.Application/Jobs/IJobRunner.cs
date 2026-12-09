namespace Hasana.Application.Jobs;

/// <summary>Runs a queued job of one type from its stored payload.</summary>
public interface IJobRunner
{
    Task RunAsync(string payload, CancellationToken cancellationToken);
}
