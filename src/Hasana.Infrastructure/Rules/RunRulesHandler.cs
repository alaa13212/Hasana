using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>
///     Runs the Rules started for a task, each with the rights of a plain member of its project's team. A Rule runs when the task passes its conditions as the Rules before it
///     left the task, and its <see cref="RuleRun" /> keeps which actions were done and which were refused. What the job finished in an earlier attempt is not done again.
/// </summary>
internal sealed class RunRulesHandler(
    HasanaDbContext db,
    IWorkChanges changes,
    IChangeActor actor,
    IRuleConditions conditions,
    ILiveReach reach,
    ITaskService tasks,
    ITaskHomeService homes,
    TimeProvider clock,
    ILogger<RunRulesHandler> logger) : IJobHandler<RunRules>
{
    public async Task HandleAsync(RunRules job, CancellationToken cancellationToken)
    {
        Dictionary<long, Rule> rules = await db.Rules.Running().AsNoTracking().Where(rule => job.RuleIds.Contains(rule.Id))
            .Include(rule => rule.Project).Include(rule => rule.Actions).ToDictionaryAsync(rule => rule.Id, cancellationToken);
        foreach ((int index, long ruleId) in job.RuleIds.Index())
        {
            if (!rules.TryGetValue(ruleId, out Rule? rule))
                continue;

            actor.ActAs(SystemActor.OfRule(rule, job.Cause));
            RuleTurn turn = new(job, index + 1, rule);
            if (await TryBeginAsync(turn, cancellationToken) is not { } runId)
                continue;

            foreach (RuleAction action in rule.Actions.OrderBy(action => action.Position))
                await TryRunAsync(new RuleStep(turn, runId, action), cancellationToken);
        }

        await db.RuleProgress.Where(progress => progress.Id == job.ProgressId).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Begins the run of the Rule whose turn it is, or finds the one an earlier attempt began; the id of the run, or null when the Rule does not run or has already.</summary>
    private async Task<long?> TryBeginAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        long? runId = null;
        try
        {
            await changes.ChangeTogetherAsync(async () =>
            {
                runId = null;
                db.ChangeTracker.Clear();
                Guid progressId = turn.Job.ProgressId;
                int place = turn.Place;
                int begun = await db.RuleProgress.Where(progress => progress.Id == progressId && progress.RulePlace < place)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(progress => progress.RulePlace, place).SetProperty(progress => progress.ActionPosition, 0).SetProperty(progress => progress.RunId, (long?)null), cancellationToken);
                if (begun == 0)
                {
                    runId = await db.RuleProgress.Where(progress => progress.Id == progressId && progress.RulePlace == place).Select(progress => progress.RunId).SingleOrDefaultAsync(cancellationToken);
                    return;
                }

                if (!await IsToRunAsync(turn, cancellationToken))
                    return;

                RuleRun run = RunOf(turn);
                db.RuleRuns.Add(run);
                await changes.SaveSoFarAsync(cancellationToken);
                await db.RuleProgress.Where(progress => progress.Id == progressId).ExecuteUpdateAsync(setters => setters.SetProperty(progress => progress.RunId, run.Id), cancellationToken);
                RecordRun(turn);
                runId = run.Id;
            }, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Rule {RuleId} of project {ProjectId} left task {TaskId} alone: {Refusal}", turn.Rule.Id, turn.Rule.ProjectId, turn.Job.TaskId, refused.Reason);
            return null;
        }

        return runId;
    }

    private async Task<bool> IsToRunAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        long taskId = turn.Job.TaskId;
        if (!await db.Tasks.AnyAsync(task => task.Id == taskId, cancellationToken) || !await IsStillStartedAsync(turn, cancellationToken) || await IsWornOutAsync(turn, cancellationToken))
            return false;

        return await conditions.AreMetAsync(turn.Rule, taskId, cancellationToken);
    }

    /// <summary>Whether other Rules started the Rule on the task <see cref="RuleRun.MAX_SET_OFF_BY_RULES" /> times already after the change the job goes back to.</summary>
    private async Task<bool> IsWornOutAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        if (turn.Job.Cause.Chain.Length == 0)
            return false;

        (long ruleId, long taskId, Guid causeId) = (turn.Rule.Id, turn.Job.TaskId, turn.Job.CauseId);
        bool isWornOut = await db.RuleRuns.CountAsync(run => run.CauseId == causeId && run.RuleId == ruleId && run.TaskId == taskId && run.SetOffByKind == ActorKind.Rule, cancellationToken)
                         >= RuleRun.MAX_SET_OFF_BY_RULES;
        if (isWornOut)
            logger.LogWarning("Rule {RuleId} of project {ProjectId} left task {TaskId} alone: other Rules set it off {Count} times after one change", ruleId, turn.Rule.ProjectId, taskId, RuleRun.MAX_SET_OFF_BY_RULES);

        return isWornOut;
    }

    private RuleRun RunOf(RuleTurn turn)
    {
        (RunRules job, Rule rule) = (turn.Job, turn.Rule);
        bool isSetOffByRule = job.Cause.Chain.Length > 0;
        return new RuleRun
        {
            RuleId = rule.Id,
            TaskId = job.TaskId,
            At = clock.GetUtcNow(),
            Trigger = rule.TriggerKind,
            SetOffByKind = isSetOffByRule ? ActorKind.Rule : job.Cause.SetOffBy.Kind,
            SetOffById = isSetOffByRule ? null : job.Cause.SetOffBy.PersonId,
            SetOffByRuleId = isSetOffByRule ? job.Cause.Chain[^1] : null,
            CauseId = job.CauseId,
        };
    }

    private async Task TryRunAsync(RuleStep step, CancellationToken cancellationToken)
    {
        try
        {
            await changes.ChangeTogetherAsync(async () =>
            {
                if (!await TryFinishAsync(step, cancellationToken))
                    return;

                if (!await IsStillStartedAsync(step.Turn, cancellationToken))
                    throw new RefusedException(Refusal.RuleDateMoved);

                await RunAsync(step, cancellationToken);
                await KeepAsync(step, null, cancellationToken);
            }, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Rule {RuleId} of project {ProjectId} skipped action {Position} on task {TaskId}: {Refusal}",
                step.Turn.Rule.Id, step.Turn.Rule.ProjectId, step.Action.Position, step.Turn.Job.TaskId, refused.Reason);
            await changes.ChangeTogetherAsync(async () =>
            {
                if (await TryFinishAsync(step, cancellationToken))
                    await KeepAsync(step, refused.Reason, cancellationToken);
            }, cancellationToken);
        }
    }

    /// <summary>Moves the job's progress on to <paramref name="step" />; false when it has come that far already.</summary>
    private async Task<bool> TryFinishAsync(RuleStep step, CancellationToken cancellationToken)
    {
        Guid progressId = step.Turn.Job.ProgressId;
        int place = step.Turn.Place;
        int position = step.Action.Position;
        return await db.RuleProgress.Where(progress => progress.Id == progressId && progress.RulePlace == place && progress.ActionPosition < position)
            .ExecuteUpdateAsync(setters => setters.SetProperty(progress => progress.ActionPosition, position), cancellationToken) > 0;
    }

    /// <summary>Keeps in the run that the action was done, or skipped for <paramref name="skippedFor" />.</summary>
    private async Task KeepAsync(RuleStep step, Refusal? skippedFor, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        RuleRunAction kept = RuleRunAction.Of(step.Action, skippedFor?.ToString());
        kept.RunId = step.RunId;
        db.RuleRunActions.Add(kept);
        await changes.SaveSoFarAsync(cancellationToken);
        RecordRun(step.Turn);
    }

    private void RecordRun(RuleTurn turn) => reach.Record(db, [new LiveItem(LiveItemKind.RuleRuns, turn.Rule.ProjectId)]);

    /// <summary>
    ///     Whether a Rule started for a date still starts for it, holding its project and the task: the Rule runs as it did, and the task has the date unpaused, is one the
    ///     Rule is about and is open or was closed by the job itself. Always true for a Rule a change started.
    /// </summary>
    private async Task<bool> IsStillStartedAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        if (turn.Job.DateRuns.FirstOrDefault(run => run.RuleId == turn.Rule.Id) is not { } started)
            return true;

        bool isStarted = false;
        await changes.ChangeTaskHomeAsync(new HomeKey(turn.Job.TaskId, turn.Rule.ProjectId), async task =>
        {
            Rule? rule = await db.Rules.Running().AsNoTracking().Where(db.IsForTask(task.Id)).SingleOrDefaultAsync(item => item.Id == turn.Rule.Id, cancellationToken);
            isStarted = rule is not null && RuleDateRun.For(rule, task) is { } now && now.IsSameAs(started)
                        && (started.Date != RuleDate.Due || !await db.OpenDueDatePauses.AnyAsync(pause => pause.TaskId == task.Id, cancellationToken))
                        && (task.ClosedAt is null || await IsClosedByAsync(turn.Job, cancellationToken));
        }, cancellationToken);
        if (!isStarted)
            logger.LogInformation("Rule {RuleId} of project {ProjectId} left task {TaskId} alone: what its date started no longer stands", turn.Rule.Id, turn.Rule.ProjectId, turn.Job.TaskId);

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
        long taskId = step.Turn.Job.TaskId;
        switch (step.Action.Effect)
        {
            case { Kind: RuleActionKind.MoveToSection, SectionId: { } sectionId }:
                await homes.MoveTaskAsync(new MoveTaskForm { TaskId = taskId, ProjectId = step.Turn.Rule.ProjectId, SectionId = sectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.MoveToSection }:
                throw new RefusedException(Refusal.UnknownSection);
            case { Kind: RuleActionKind.SetStatus, Status: { } status }:
                await tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Rule {step.Turn.Rule.Id} has an action of kind {step.Action.Kind} with nothing to do.");
        }
    }

    /// <summary>One action of a run.</summary>
    private readonly record struct RuleStep(RuleTurn Turn, long RunId, RuleAction Action);

    /// <summary>The turn of one Rule in a job.</summary>
    /// <param name="Place">Where the Rule stands among those the job runs, counting from 1.</param>
    private readonly record struct RuleTurn(RunRules Job, int Place, Rule Rule);
}
