using Hasana.Application.Jobs;
using Hasana.Domain.Import;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>
///     Runs the next step of a load and queues the one after it: brings in a crawled project, once they are in joins the milestones, dependencies and Task templates across them and reports the project templates, then brings in each crawled
///     portfolio and then each crawled goal, then writes the links to tasks and projects as Mentions and ends the load. A joining or link step that fails runs again with its job until it has failed every try.
/// </summary>
internal sealed class ImportSliceHandler(IImportProgress progress, IProjectLoader projects, IPortfolioLoader portfolios, IGoalLoader goals, IImportMilestones milestones, IImportDependencies dependencies, IImportTaskTemplates taskTemplates, IImportProjectTemplates projectTemplates, IImportLinks links, IImportProjectLinks projectLinks, ILogger<ImportSliceHandler> logger) : IJobHandler<ImportSlice>
{
    public async Task HandleAsync(ImportSlice job, CancellationToken cancellationToken)
    {
        if (await progress.NextAsync(job, cancellationToken) is not { } step)
            return;

        try
        {
            await RunAsync(step, cancellationToken);
        }
        catch (ImportEndedException)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            if (await ShouldRunAgainAsync(step, exception, cancellationToken))
                throw;
        }
    }

    private async Task RunAsync(ImportStep step, CancellationToken cancellationToken)
    {
        switch (step.Kind)
        {
            case ImportStepKind.Project:
                await projects.LoadAsync(new ProjectLoad(step.LoadId, step.StarterId, step.SourceId), cancellationToken);
                break;
            case ImportStepKind.Join:
                await milestones.SettleAsync(step.LoadId, cancellationToken);
                await dependencies.MakeAsync(step.LoadId, cancellationToken);
                await taskTemplates.ListInProjectsAsync(step.LoadId, cancellationToken);
                await projectTemplates.ReportAsync(step.LoadId, cancellationToken);
                break;
            case ImportStepKind.Portfolio:
                await portfolios.LoadAsync(new PortfolioLoad(step.LoadId, step.SourceId), cancellationToken);
                break;
            case ImportStepKind.Goal:
                await goals.LoadAsync(new GoalLoad(step.LoadId, step.SourceId), cancellationToken);
                break;
            case ImportStepKind.Link:
                await links.LinkAsync(step.LoadId, cancellationToken);
                await projectLinks.LinkAsync(step.LoadId, cancellationToken);
                await progress.EndAsync(step.LoadId, ImportLoadState.Finished, cancellationToken);
                return;
        }

        await progress.DoneAsync(step, cancellationToken);
    }

    /// <summary>Counts the failure of <paramref name="step" />; whether the job is to run it again, false once the load has ended.</summary>
    private async Task<bool> ShouldRunAgainAsync(ImportStep step, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            if (await progress.FailAsync(step, cancellationToken))
            {
                logger.LogError(exception, "Asana import: a step of a load failed for good, so the load failed; it keeps what it added only when the step is Link. Load={LoadId} Step={Step} Source={SourceId}",
                    step.LoadId, step.Kind, step.SourceId);
                return false;
            }
        }
        catch (ImportEndedException)
        {
            return false;
        }

        logger.LogWarning(exception, "Asana import: a step of a load failed; the load keeps what it added and the step runs again. Load={LoadId} Step={Step}", step.LoadId, step.Kind);
        return true;
    }
}
