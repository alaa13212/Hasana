using Hasana.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Runs the due jobs of <paramref name="types" /> on the server with <paramref name="server" />, without moving its clock.</summary>
internal sealed class DueJobs(HasanaSession server, params string[] types) : IDisposable
{
    /// <summary>The longest a job takes to end.</summary>
    private static readonly TimeSpan JOB_TIMEOUT = TimeSpan.FromMinutes(2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly JobLane _lane = new(types, false);
    private readonly JobWorker _worker = ActivatorUtilities.CreateInstance<JobWorker>(server.Services);

    /// <summary>Runs due jobs until <paramref name="isDone" /> holds; fails with <paramref name="failure" /> when no job is left and it still does not.</summary>
    /// <remarks>Reads the condition again once no job is left, because the server's own worker may have ended the last one meanwhile.</remarks>
    public async Task RunUntilAsync(Func<Task<bool>> isDone, string failure)
    {
        while (!await isDone())
        {
            if (!await TryRunNextAsync())
                Assert.True(await isDone(), failure);
        }
    }

    /// <summary>Runs the next due job; false when there is none.</summary>
    public async Task<bool> TryRunNextAsync()
    {
        bool hasRun = false;
        await server.RunAsync(async () => hasRun = await _worker.TryRunNextAsync(_lane, Ct)).WaitAsync(JOB_TIMEOUT, TimeProvider.System, Ct);
        return hasRun;
    }

    public void Dispose() => _worker.Dispose();
}
