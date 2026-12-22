using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     Brings the next crawled project of a load, or once they are in its next crawled portfolio, into Hasana and queues the slice after it, ending the load failed when one cannot be brought in; once none is left, runs the link step,
///     which turns the links to Asana tasks the load brought in into Mentions, and ends the load. A failed link step keeps what the load brought in and is run again with the job, until
///     it has failed every try and the load ends failed, still keeping it.
/// </summary>
internal sealed class ImportSliceHandler(IImportProgress progress, IProjectLoader projects, IPortfolioLoader portfolios, IImportLinks links, ILogger<ImportSliceHandler> logger) : IJobHandler<ImportSlice>
{
    public async Task HandleAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        if (await progress.NextAsync(job, cancellationToken) is not { } step)
            return;

        if (step is { AsanaProjectId: null, AsanaPortfolioId: null })
        {
            await LinkAsync(step, cancellationToken);
            return;
        }

        try
        {
            if (step.AsanaProjectId is { } projectId)
                await projects.LoadAsync(new ProjectLoad(step.LoadId, step.StarterId, projectId), cancellationToken);
            else if (step.AsanaPortfolioId is { } portfolioId)
                await portfolios.LoadAsync(new PortfolioLoad(step.LoadId, portfolioId), cancellationToken);

            await progress.DoneAsync(step, cancellationToken);
        }
        catch (ImportEndedException)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Asana import: loading a crawled project or portfolio failed, so the load fails and what it added is removed. Load={LoadId} Project={ProjectId} Portfolio={PortfolioId}",
                step.LoadId, step.AsanaProjectId, step.AsanaPortfolioId);
            await progress.EndAsync(step.LoadId, ImportLoadState.Failed, cancellationToken);
        }
    }

    /// <summary>Runs the link step and ends the load finished; when the step fails, throws, keeping the load running, so the job runs it again, or after its last try ends the load failed.</summary>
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
            if (await ShouldLinkAgainAsync(step, exception, cancellationToken))
                throw;
        }
    }

    /// <summary>Counts the failure of the link step of <paramref name="step" />; whether the job is to run it again, false once the load has ended.</summary>
    private async Task<bool> ShouldLinkAgainAsync(ImportStep step, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            if (await progress.FailLinkingAsync(step.LoadId, cancellationToken))
            {
                logger.LogError(exception, "Asana import: the link step, which writes the links to Asana tasks as Mentions, failed its last try; the load failed and keeps what it added. Load={LoadId}",
                    step.LoadId);
                return false;
            }
        }
        catch (ImportEndedException)
        {
            return false;
        }

        logger.LogWarning(exception, "Asana import: the link step, which writes the links to Asana tasks as Mentions, failed; the load keeps what it added and the step runs again. Load={LoadId}",
            step.LoadId);
        return true;
    }
}
