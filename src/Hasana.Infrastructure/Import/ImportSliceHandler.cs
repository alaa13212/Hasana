using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     Brings the next crawled project of a load into Hasana and queues the slice after it, ending the load failed when one cannot be brought in; once none is left, runs the link step,
///     which turns the links to Asana tasks the load brought in into Mentions, and ends the load. A failed link step keeps what the load brought in and is run again with the job.
/// </summary>
internal sealed class ImportSliceHandler(IImportProgress progress, IProjectLoader loader, IImportLinks links, ILogger<ImportSliceHandler> logger) : IJobHandler<ImportSlice>
{
    public async Task HandleAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        if (await progress.NextAsync(job, cancellationToken) is not { } step)
            return;

        if (step.AsanaProjectId is not { } projectId)
        {
            await LinkAsync(step, cancellationToken);
            return;
        }

        try
        {
            await loader.LoadAsync(new ProjectLoad(step.LoadId, step.StarterId, projectId), cancellationToken);
            await progress.DoneAsync(step, cancellationToken);
        }
        catch (ImportEndedException)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Asana import: loading a crawled project failed, so the load fails and what it added is removed. Load={LoadId} Project={ProjectId}", step.LoadId, projectId);
            await progress.EndAsync(step.LoadId, ImportLoadState.Failed, cancellationToken);
        }
    }

    /// <summary>Runs the link step and ends the load finished; throws, keeping the load running, when the step fails, so the job runs it again.</summary>
    private async Task LinkAsync(ImportStep step, CancellationToken cancellationToken)
    {
        try
        {
            await links.LinkAsync(step.LoadId, cancellationToken);
            await progress.EndAsync(step.LoadId, ImportLoadState.Finished, cancellationToken);
        }
        catch (ImportEndedException)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Asana import: the link step, which writes the links to Asana tasks as Mentions, failed; the load keeps what it added and the step runs again. Load={LoadId}",
                step.LoadId);
            throw;
        }
    }
}
