using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>Brings the next crawled project of a load into Hasana and queues the slice after it; ends the load when none is left or one cannot be brought in.</summary>
internal sealed class ImportSliceHandler(IImportProgress progress, IProjectLoader loader, ILogger<ImportSliceHandler> logger) : IJobHandler<ImportSlice>
{
    public async Task HandleAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        if (await progress.NextAsync(job, cancellationToken) is not { } step)
            return;

        if (step.AsanaProjectId is not { } projectId)
        {
            await progress.EndAsync(step.LoadId, ImportLoadState.Finished, cancellationToken);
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
}
