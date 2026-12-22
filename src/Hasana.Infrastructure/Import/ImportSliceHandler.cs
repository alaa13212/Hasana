using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     Runs the next step of a load and queues the one after it: brings in a crawled project or, once they are in, a crawled portfolio or, once none is left, joins the milestones and
///     dependencies across the projects, links the tasks and ends the load.
///     A project, portfolio or join that fails ends the load failed and removes what it added; a failed link step runs again with its job and, once every try failed, ends the load failed but keeps it.
/// </summary>
internal sealed class ImportSliceHandler(IImportProgress progress, IProjectLoader projects, IPortfolioLoader portfolios, IImportMilestones milestones, IImportDependencies dependencies, IImportLinks links, ILogger<ImportSliceHandler> logger) : IJobHandler<ImportSlice>
{
    public async Task HandleAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        if (await progress.NextAsync(job, cancellationToken) is not { } step)
            return;

        if (step is { AsanaProjectId: null, AsanaPortfolioId: null })
        {
            if (await TryJoinAsync(step, cancellationToken))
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

    /// <summary>Settles the milestones and makes the dependencies across the projects of the load; false once the load has ended, failed when either could not be done.</summary>
    private async Task<bool> TryJoinAsync(ImportStep step, CancellationToken cancellationToken)
    {
        try
        {
            await milestones.SettleAsync(step.LoadId, cancellationToken);
            await dependencies.MakeAsync(step.LoadId, cancellationToken);
            return true;
        }
        catch (ImportEndedException)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Asana import: joining the milestones and dependencies across the projects of a load failed, so the load fails and what it added is removed. Load={LoadId}", step.LoadId);
            await progress.EndAsync(step.LoadId, ImportLoadState.Failed, cancellationToken);
        }

        return false;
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
