using System.Text.Json;

namespace Hasana.Application.Jobs;

/// <summary>Runs queued jobs of type <typeparamref name="TJob" /> with their <see cref="IJobHandler{TJob}" />.</summary>
public sealed class JobRunner<TJob>(IJobHandler<TJob> handler) : IJobRunner where TJob : notnull
{
    /// <summary>The name jobs of this type are queued under.</summary>
    public static string Type { get; } = typeof(TJob).FullName!;

    /// <summary>The stored payload of <paramref name="job" />.</summary>
    public static string Serialize(TJob job) => JsonSerializer.Serialize(job);

    /// <summary>The job stored as <paramref name="payload" />.</summary>
    public static TJob Deserialize(string payload) => JsonSerializer.Deserialize<TJob>(payload)!;

    public Task RunAsync(string payload, CancellationToken cancellationToken) =>
        handler.HandleAsync(Deserialize(payload), cancellationToken);
}
