using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>
///     Runs the Rules started for a task, each with the rights of a plain member of its project's team, skipping the actions refused to it, those the job finished in an
///     earlier attempt, and those of a Rule started for a date that no longer stands.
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
                if (await TryFinishAsync(step, cancellationToken) && await IsStillStartedAsync(step, cancellationToken))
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

    /// <summary>
    ///     Whether a Rule started for a date still starts for it, holding its project and the task: the Rule runs as it did, and the task has the date unpaused, is listed by
    ///     the project and is open or was closed by the job itself. Always true for a Rule a change started.
    /// </summary>
    private async Task<bool> IsStillStartedAsync(RuleStep step, CancellationToken cancellationToken)
    {
        if (step.Job.DateRuns.FirstOrDefault(run => run.RuleId == step.Rule.Id) is not { } started)
            return true;

        bool isStarted = false;
        await changes.ChangeTaskHomeAsync(new HomeKey(step.Job.TaskId, step.Rule.ProjectId), async task =>
        {
            Rule? rule = await db.Rules.Running().AsNoTracking().SingleOrDefaultAsync(item => item.Id == step.Rule.Id, cancellationToken);
            isStarted = rule is not null && RuleDateRun.For(rule, task) is { } now && now.IsSameAs(started)
                        && await db.TaskHomes.AnyAsync(home => home.TaskId == task.Id && home.ProjectId == rule.ProjectId, cancellationToken)
                        && (started.Date != RuleDate.Due || !await db.OpenDueDatePauses.AnyAsync(pause => pause.TaskId == task.Id, cancellationToken))
                        && (task.ClosedAt is null || await IsClosedByAsync(step.Job, cancellationToken));
        }, cancellationToken);
        if (!isStarted)
            logger.LogInformation("Rule {RuleId} of project {ProjectId} left task {TaskId} alone: what its date started no longer stands", step.Rule.Id, step.Rule.ProjectId, step.Job.TaskId);

        return isStarted;
    }

    /// <summary>Whether a Rule of <paramref name="job" /> made the last change of the task's status, which closed it.</summary>
    private async Task<bool> IsClosedByAsync(RunRules job, CancellationToken cancellationToken)
    {
        TaskActivity? last = await db.TaskActivities.AsNoTracking().Where(entry => entry.TaskId == job.TaskId && entry.Kind == ActivityKind.StatusChanged)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id).FirstOrDefaultAsync(cancellationToken);
        return last is { RuleId: { } ruleId } && job.RuleIds.Contains(ruleId) && WorkStatusExtensions.CLOSED_NAMES.Contains(last.To);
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
