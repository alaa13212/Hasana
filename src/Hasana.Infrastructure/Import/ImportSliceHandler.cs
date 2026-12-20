using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     Brings the next crawled project of a load into Hasana and queues the slice after it; once none is left, turns the links to Asana tasks the load brought in into Mentions and
///     ends the load. Ends it failed when a project or the links cannot be brought in.
/// </summary>
internal sealed class ImportSliceHandler(IImportProgress progress, IProjectLoader loader, IImportLinks links, ILogger<ImportSliceHandler> logger) : IJobHandler<ImportSlice>
{
    public async Task HandleAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        if (await progress.NextAsync(job, cancellationToken) is not { } step)
            return;

        try
        {
            if (step.AsanaProjectId is { } projectId)
            {
                await loader.LoadAsync(new ProjectLoad(step.LoadId, step.StarterId, projectId), cancellationToken);
                await progress.DoneAsync(step, cancellationToken);
                return;
            }

            await links.LinkAsync(step.LoadId, cancellationToken);
            await progress.EndAsync(step.LoadId, ImportLoadState.Finished, cancellationToken);
        }
        catch (ImportEndedException)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Asana import: a slice of the load failed, so the load fails and what it added is removed. Load={LoadId} Project={ProjectId}", step.LoadId,
                step.AsanaProjectId);
            await progress.EndAsync(step.LoadId, ImportLoadState.Failed, cancellationToken);
        }
    }
}
