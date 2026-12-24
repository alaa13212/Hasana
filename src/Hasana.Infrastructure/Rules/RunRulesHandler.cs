using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>
///     Runs the Rules a change started, each with the rights of a plain member of its project's team, skipping the actions refused to it and those the job finished in an
///     earlier attempt.
/// </summary>
internal sealed class RunRulesHandler(HasanaDbContext db, IWorkChanges changes, IChangeActor actor, ITaskService tasks, ITaskHomeService homes, ILogger<RunRulesHandler> logger) : IJobHandler<RunRules>
{
    public async Task HandleAsync(RunRules job, CancellationToken cancellationToken)
    {
        Dictionary<long, Rule> rules = await db.Rules.Running().AsNoTracking().Where(rule => job.RuleIds.Contains(rule.Id))
            .Include(rule => rule.Project).Include(rule => rule.Actions).ToDictionaryAsync(rule => rule.Id, cancellationToken);
        foreach ((int index, long ruleId) in job.RuleIds.Index())
        {
            if (!rules.TryGetValue(ruleId, out Rule? rule))
                continue;

            actor.ActAs(SystemActor.OfRule(rule, job.SetOffBy));
            foreach (RuleAction action in rule.Actions.OrderBy(action => action.Position))
                await TryRunAsync(new RuleStep(job, index + 1, rule, action), cancellationToken);
        }

        await db.RuleProgress.Where(progress => progress.Id == job.ProgressId).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task TryRunAsync(RuleStep step, CancellationToken cancellationToken)
    {
        try
        {
            await changes.ChangeTogetherAsync(async () =>
            {
                if (await TryFinishAsync(step, cancellationToken))
                    await RunAsync(step, cancellationToken);
            }, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Rule {RuleId} of project {ProjectId} skipped action {Position} on task {TaskId}: {Refusal}",
                step.Rule.Id, step.Rule.ProjectId, step.Action.Position, step.Job.TaskId, refused.Reason);
            await TryFinishAsync(step, cancellationToken);
        }
    }

    /// <summary>Moves the job's progress on to <paramref name="step" />; false when it has come that far already.</summary>
    private async Task<bool> TryFinishAsync(RuleStep step, CancellationToken cancellationToken)
    {
        int place = step.RulePlace;
        int position = step.Action.Position;
        return await db.RuleProgress
            .Where(progress => progress.Id == step.Job.ProgressId && (progress.RulePlace < place || progress.RulePlace == place && progress.ActionPosition < position))
            .ExecuteUpdateAsync(setters => setters.SetProperty(progress => progress.RulePlace, place).SetProperty(progress => progress.ActionPosition, position), cancellationToken) > 0;
    }

    private async Task RunAsync(RuleStep step, CancellationToken cancellationToken)
    {
        long taskId = step.Job.TaskId;
        switch (step.Action.Effect)
        {
            case { Kind: RuleActionKind.MoveToSection, SectionId: { } sectionId }:
                await homes.MoveTaskAsync(new MoveTaskForm { TaskId = taskId, ProjectId = step.Rule.ProjectId, SectionId = sectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.MoveToSection }:
                throw new RefusedException(Refusal.UnknownSection);
            case { Kind: RuleActionKind.SetStatus, Status: { } status }:
                await tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Rule {step.Rule.Id} has an action of kind {step.Action.Kind} with nothing to do.");
        }
    }

    /// <summary>One action the job does.</summary>
    /// <param name="RulePlace">Where the Rule stands among those the job runs, counting from 1.</param>
    private readonly record struct RuleStep(RunRules Job, int RulePlace, Rule Rule, RuleAction Action);
}
