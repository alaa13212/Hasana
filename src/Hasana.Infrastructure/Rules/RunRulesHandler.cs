using System.Linq.Expressions;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>
///     Runs the Rules started for a task, each with the rights of a plain member of its project's team, of a Dispatcher of its Intake's team or of the person whose My Tasks it is of. A Rule runs when the task passes its conditions as the Rules before
///     it left the task and takes a route with an action on it, and its <see cref="RuleRun" /> keeps which actions were done, some with a note, and why the others were not, or that it was stopped. Each step reads the Rule again
///     while its project, team or person is held, and one that was deleted, switched off or changed does nothing more. What the job finished in an earlier attempt is not done again.
/// </summary>
internal sealed class RunRulesHandler(
    HasanaDbContext db,
    IWorkChanges changes,
    IChangeActor actor,
    IRuleConditions conditions,
    IRuleFaults faults,
    IRuleChecks checks,
    ILiveReach reach,
    IRuleEffects effects,
    IMyTaskListing listing,
    IOwedAnswers owedAnswers,
    IVisibility visibility,
    TimeProvider clock,
    ILogger<RunRulesHandler> logger) : IJobHandler<RunRules>
{
    public async Task HandleAsync(RunRules job, CancellationToken cancellationToken)
    {
        Dictionary<long, Rule> rules = await db.Rules.AsNoTracking().Where(rule => job.RuleIds.Contains(rule.Id)).Include(rule => rule.Project).ToDictionaryAsync(rule => rule.Id, cancellationToken);
        foreach ((int index, long ruleId) in job.RuleIds.Index())
        {
            if (rules.TryGetValue(ruleId, out Rule? rule))
                await TakeTurnAsync(new RuleTurn(job, index + 1, rule), cancellationToken);
        }

        await db.RuleProgress.Where(progress => progress.Id == job.ProgressId).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task TakeTurnAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        await ActForAsync(turn, cancellationToken);
        if (await TryBeginAsync(turn, cancellationToken) is not { } begun)
            return;

        try
        {
            List<RuleRunAction> actions = await db.RuleRunActions.AsNoTracking().Where(action => action.RunId == begun.RunId).OrderBy(action => action.Position).ToListAsync(cancellationToken);
            foreach (RuleRunAction action in actions)
                await TryRunAsync(new RuleStep(turn, begun, action), cancellationToken);
        }
        finally
        {
            reach.Record(db, [LiveItem.RuleRunsOf(turn.Rule.Holder)]);
        }
    }

    /// <summary>Has what follows made by the Rule whose turn it is, or by its person for one of My Tasks, which changes nothing but their own order.</summary>
    private async Task ActForAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        if (turn.Rule.PersonId is { } personId)
        {
            actor.RecordAs(personId);
            return;
        }

        SystemActor acting = SystemActor.OfRule(turn.Rule, await ReadCauseAsync(turn, cancellationToken));
        actor.ActAs(turn.Rule.Holder.IsIntake ? acting.Holding(turn.Job.TaskId) : acting);
    }

    /// <summary>What set off the Rule whose turn it is, with the Rules that led to the date it started for, or to the Intake where the task's Triage target passed.</summary>
    private async Task<RuleCause> ReadCauseAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        if (turn.Rule is { TriggerKind: RuleTriggerKind.TriageTargetPassed, TeamId: { } teamId })
        {
            long[] senders = await db.RuleIntakeCauses.Where(cause => cause.TaskId == turn.Job.TaskId && cause.TeamId == teamId).Select(cause => cause.RuleId).ToArrayAsync(cancellationToken);
            return turn.Job.Cause with { Earlier = senders };
        }

        if (turn.Job.DateRuns.FirstOrDefault(run => run.RuleId == turn.Rule.Id) is not { } started)
            return turn.Job.Cause;

        long[] earlier = await db.RuleDateCauses.Where(cause => cause.TaskId == started.TaskId && cause.Date == started.Date && cause.On == started.On).Select(cause => cause.RuleId)
            .ToArrayAsync(cancellationToken);
        return turn.Job.Cause with { Earlier = earlier };
    }

    /// <summary>Begins the run of the Rule whose turn it is, or finds the one an earlier attempt began; null when the Rule does not run, was stopped or has run already.</summary>
    private async Task<BegunRun?> TryBeginAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        BegunRun? begun = null;
        (Guid progressId, int place) = (turn.Job.ProgressId, turn.Place);
        IQueryable<RuleProgress> ofJob = db.RuleProgress.Where(progress => progress.Id == progressId);
        try
        {
            await new RuleHold(turn.Rule.Holder).ChangeAsync(changes, async () =>
            {
                begun = null;
                int moved = await ofJob.Where(progress => progress.RulePlace < place)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(progress => progress.RulePlace, place).SetProperty(progress => progress.ActionPosition, 0)
                        .SetProperty(progress => progress.RunId, (long?)null).SetProperty(progress => progress.RuleVersion, 0), cancellationToken);
                if (moved == 0)
                {
                    RuleProgress? earlier = await ofJob.AsNoTracking().SingleOrDefaultAsync(progress => progress.RulePlace == place, cancellationToken);
                    begun = earlier?.RunId is { } earlierId ? new BegunRun(earlierId, earlier.RuleVersion) : null;
                    return;
                }

                if (await FindToRunAsync(turn, cancellationToken) is not var (rule, route))
                    return;

                if (await IsWornOutAsync(turn, cancellationToken))
                {
                    await StopAsync(turn, rule, cancellationToken);
                    return;
                }

                RuleRun run = RunOf(turn.Job, rule);
                run.Route = route.Route;
                run.Actions = route.Actions.Select(action => RuleRunAction.Of(action, nameof(Refusal.RuleActionNotReached))).ToList();
                db.RuleRuns.Add(run);
                await changes.SaveSoFarAsync(cancellationToken);
                begun = new BegunRun(run.Id, rule.Version);
                await ofJob.ExecuteUpdateAsync(setters => setters.SetProperty(progress => progress.RunId, run.Id).SetProperty(progress => progress.RuleVersion, rule.Version), cancellationToken);
            }, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Rule {RuleId} of {Holder} left task {TaskId} alone: {Refusal}", turn.Rule.Id, turn.Rule.Holder, turn.Job.TaskId, refused.Reason);
            return null;
        }

        return begun;
    }

    /// <summary>The Rule as it is now, with its actions, and the route the task takes; null when it is not to run on the task, or not at all while its trigger or a condition names something that is gone, and when nothing is to be done on that route.</summary>
    private async Task<(Rule Rule, ChosenRoute Route)?> FindToRunAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        (long ruleId, long taskId) = (turn.Rule.Id, turn.Job.TaskId);
        Rule? rule = await db.Rules.Running().AsNoTracking().Include(item => item.Actions).Include(item => item.Seats).SingleOrDefaultAsync(item => item.Id == ruleId, cancellationToken);
        if (rule is null || rule.Trigger != turn.Job.Triggers[turn.Place - 1] || !await IsThereAsync(rule, taskId, cancellationToken) || !await IsSubjectShownAsync(turn, cancellationToken))
            return null;

        RuleHealth health = RuleFault.HealthOf((await faults.ReadAsync([rule], reader: null, cancellationToken))[rule]);
        if (health != rule.Health && (await faults.FindAsync(rule, cancellationToken)).Health != rule.Health)
            await checks.QueueAsync([rule.Id], cancellationToken);

        if (health == RuleHealth.Stops)
        {
            logger.LogWarning("Rule {RuleId} of {Holder} left task {TaskId} alone: its trigger or a condition names something that is gone", rule.Id, rule.Holder, taskId);
            return null;
        }

        if (!await IsStillStartedAsync(turn, cancellationToken))
            return null;

        return await conditions.ChooseRouteAsync(rule, taskId, cancellationToken) is { Actions.Count: > 0 } route ? (rule, route) : null;
    }

    /// <summary>Whether the task with <paramref name="taskId" /> is there for <paramref name="rule" />: for a Rule of an Intake, waiting there still, for one of a person, on their My Tasks and not given to them by a Rule unless Rules set it off, and for both no subtask unless the Rule runs on them.</summary>
    private async Task<bool> IsThereAsync(Rule rule, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> meant = db.Tasks.Where(task => task.Id == taskId);
        (long? teamId, bool canRunOnSubtasks) = (rule.TeamId, rule.CanRunOnSubtasks);
        if (teamId is { } intakeTeamId)
            meant = meant.WaitingIn(intakeTeamId, canRunOnSubtasks);

        if (rule.PersonId is not { } personId)
            return await meant.AnyAsync(cancellationToken);

        IQueryable<TaskItem> listed = await listing.QueryAsync(personId, cancellationToken);
        return await listed.AnyAsync(task => task.Id == taskId && (canRunOnSubtasks || task.ParentId == null), cancellationToken)
               && (rule.CanBeSetOffByRules || !await IsGivenByRuleAsync(personId, taskId, cancellationToken));
    }

    /// <summary>Whether a project that lists the task, and that the Rule's person may read, lists a Custom field or Tag whose change started the Rule. Always true for a Rule nothing of the kind started.</summary>
    private async Task<bool> IsSubjectShownAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        ILookup<RuleThing, long> subjects = turn.Job.Subjects.Where(subject => subject.RuleId == turn.Rule.Id).ToLookup(subject => subject.Thing, subject => subject.ThingId);
        if (subjects.Count == 0 || turn.Rule.PersonId is not { } personId)
            return true;

        ReadScope scope = await visibility.GetScopeOfAsync(personId, cancellationToken);
        List<long> projectIds = await db.ReadableHomeIdsOf(scope, turn.Job.TaskId).ToListAsync(cancellationToken);
        (long[] fieldIds, long[] tagIds) = (subjects[RuleThing.Field].ToArray(), subjects[RuleThing.Tag].ToArray());
        return await db.FieldsListedBy(projectIds).AnyAsync(field => fieldIds.Contains(field.Id), cancellationToken)
               || await db.TagsListedBy(projectIds).AnyAsync(tag => tagIds.Contains(tag.Id), cancellationToken);
    }

    /// <summary>Whether the task with <paramref name="taskId" /> is assigned to the person with <paramref name="personId" /> and a Rule gave it to them last.</summary>
    private async Task<bool> IsGivenByRuleAsync(long personId, long taskId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ActivityKind> kinds = ActivityKindExtensions.GIVING_KINDS;
        TaskActivity? last = await FindLastAsync(entry => entry.TaskId == taskId && entry.TargetId == personId && kinds.Contains(entry.Kind), cancellationToken);
        return last?.RuleId is not null && await db.Tasks.AnyAsync(task => task.Id == taskId && task.AssigneeId == personId, cancellationToken);
    }

    /// <summary>Whether other Rules started the Rule on the task <see cref="RuleRun.MAX_SET_OFF_BY_RULES" /> times already after the change the job goes back to.</summary>
    private async Task<bool> IsWornOutAsync(RuleTurn turn, CancellationToken cancellationToken) =>
        turn.Job.Cause.Chain.Length > 0 && await EarlierInLoop(turn).CountAsync(run => !run.IsStopped, cancellationToken) >= RuleRun.MAX_SET_OFF_BY_RULES;

    /// <summary>Keeps that the Rule was stopped on the task, once for all starts that go back to one change.</summary>
    private async Task StopAsync(RuleTurn turn, Rule rule, CancellationToken cancellationToken)
    {
        logger.LogWarning("Rule {RuleId} of {Holder} left task {TaskId} alone: other Rules set it off {Count} times after one change",
            rule.Id, rule.Holder, turn.Job.TaskId, RuleRun.MAX_SET_OFF_BY_RULES);
        if (await EarlierInLoop(turn).AnyAsync(run => run.IsStopped, cancellationToken))
            return;

        RuleRun stopped = RunOf(turn.Job, rule);
        stopped.IsStopped = true;
        db.RuleRuns.Add(stopped);
        await changes.SaveSoFarAsync(cancellationToken);
        reach.Record(db, [LiveItem.RuleRunsOf(rule.Holder)]);
    }

    /// <summary>The runs of the Rule on the task that other Rules set off after the change the job goes back to.</summary>
    private IQueryable<RuleRun> EarlierInLoop(RuleTurn turn)
    {
        (long ruleId, long taskId, Guid causeId) = (turn.Rule.Id, turn.Job.TaskId, turn.Job.CauseId);
        return db.RuleRuns.Where(run => run.CauseId == causeId && run.RuleId == ruleId && run.TaskId == taskId && run.SetOffByKind == ActorKind.Rule);
    }

    /// <summary>A run of <paramref name="rule" /> for <paramref name="job" />, without actions yet.</summary>
    private RuleRun RunOf(RunRules job, Rule rule)
    {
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
            await new RuleHold(step.Turn.Rule.Holder, step.Action.Effect.ProjectId).ChangeAsync(changes, async () =>
            {
                if (!await TryFinishAsync(step, cancellationToken))
                    return;

                if (await ReasonToStopAsync(step, cancellationToken) is { } reason)
                    throw new RefusedException(reason);

                RuleRunNote? note = await effects.ApplyAsync(new RuleDeed(step.Turn.Rule, step.Action.Effect, step.Turn.Job.TaskId), cancellationToken);
                await KeepAsync(step, new StepOutcome(null, note), cancellationToken);
            }, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Rule {RuleId} of {Holder} skipped action {Position} on task {TaskId}: {Refusal}",
                step.Turn.Rule.Id, step.Turn.Rule.Holder, step.Action.Position, step.Turn.Job.TaskId, refused.Reason);
            await changes.ChangeTogetherAsync(async () =>
            {
                if (await TryFinishAsync(step, cancellationToken))
                    await KeepAsync(step, new StepOutcome(refused.Reason, null), cancellationToken);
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

    /// <summary>Keeps in the run that the action came to <paramref name="outcome" />; nothing for a run that is gone.</summary>
    private async Task KeepAsync(RuleStep step, StepOutcome outcome, CancellationToken cancellationToken)
    {
        (long runId, int position, string? reason) = (step.Begun.RunId, step.Action.Position, outcome.SkippedFor?.ToString());
        await db.RuleRunActions.Where(action => action.RunId == runId && action.Position == position)
            .ExecuteUpdateAsync(setters => setters.SetProperty(action => action.SkippedFor, reason).SetProperty(action => action.Note, outcome.Note), cancellationToken);
    }

    /// <summary>Why the Rule, read again, is not to do anything more in the run; null when it is.</summary>
    private async Task<Refusal?> ReasonToStopAsync(RuleStep step, CancellationToken cancellationToken)
    {
        long ruleId = step.Turn.Rule.Id;
        Rule? now = await db.Rules.Standing().AsNoTracking().Include(rule => rule.Project).Include(rule => rule.Person).Include(rule => rule.Actions).Include(rule => rule.Seats).SingleOrDefaultAsync(rule => rule.Id == ruleId, cancellationToken);
        return now switch
        {
            null => Refusal.UnknownRule,
            { IsOn: false } => Refusal.RuleSwitchedOff,
            { Project.CompletedAt: not null } => Refusal.RuleProjectCompleted,
            { Person.DeactivatedAt: not null } => Refusal.RulePersonDeactivated,
            { Version: var version } when version != step.Begun.RuleVersion => Refusal.RuleChanged,
            { TeamId: not null } when !await IsStillInReachAsync(step, now, cancellationToken) => Refusal.NotInIntake,
            _ => await IsStillStartedAsync(step.Turn, cancellationToken) ? await FindFaultAsync(now, step.Action.Position, cancellationToken) : Refusal.RuleDateMoved,
        };
    }

    /// <summary>Whether <paramref name="rule" />, one of an Intake, may go on with <paramref name="step" />, holding the task: it waits there still, or an earlier action of the run took it out.</summary>
    private async Task<bool> IsStillInReachAsync(RuleStep step, Rule rule, CancellationToken cancellationToken)
    {
        (long runId, int position) = (step.Begun.RunId, step.Action.Position);
        bool isInReach = false;
        await changes.ChangeTasksAsync([step.Turn.Job.TaskId], async () => isInReach = await IsThereAsync(rule, step.Turn.Job.TaskId, cancellationToken)
            || await db.RuleRunActions.AnyAsync(action => action.RunId == runId && action.Position < position && action.SkippedFor == null
                                                          && (action.Kind == RuleActionKind.Assign || action.Kind == RuleActionKind.Forward), cancellationToken), cancellationToken);
        return isInReach;
    }

    /// <summary>Why the action at <paramref name="position" /> of <paramref name="rule" /> cannot be done, for something it names is gone; null when nothing is.</summary>
    private async Task<Refusal?> FindFaultAsync(Rule rule, int position, CancellationToken cancellationToken)
    {
        RuleFault? fault = (await faults.ReadAsync([rule], reader: null, cancellationToken))[rule].FirstOrDefault(item => item.Part.ActionPosition == position);
        return fault?.ToRefusal();
    }

    /// <summary>
    ///     Whether a Rule started for a date still starts for it, holding its project and the task: the Rule runs as it did, and the task has the date unpaused or had
    ///     it changed by the Rule itself, is one the Rule is about or was removed from the project by it, and is open or was closed by the job itself. Always true for a Rule a
    ///     change started.
    /// </summary>
    private async Task<bool> IsStillStartedAsync(RuleTurn turn, CancellationToken cancellationToken)
    {
        if (turn.Job.DateRuns.FirstOrDefault(run => run.RuleId == turn.Rule.Id) is not { } started)
            return true;

        if (turn.Rule.PersonId is { } personId)
            return await IsStillAwaitedAsync(personId, started, cancellationToken);

        if (turn.Rule.ProjectId is not { } projectId)
            return true;

        bool isStarted = false;
        await changes.ChangeTaskHomeAsync(new HomeKey(turn.Job.TaskId, projectId), async task =>
        {
            Rule? rule = await db.Rules.Running().AsNoTracking().SingleOrDefaultAsync(item => item.Id == turn.Rule.Id, cancellationToken);
            isStarted = rule is not null && (await db.Rules.Where(db.IsForTask(task.Id)).AnyAsync(item => item.Id == rule.Id, cancellationToken) || await IsRemovedByAsync(rule, task.Id, cancellationToken))
                                         && (RuleDateRun.For(rule, task) is { } now && now.IsSameAs(started) || await IsMovedByAsync(rule, started, cancellationToken))
                        && (started.Date != RuleDate.Due || !await db.OpenDueDatePauses.AnyAsync(pause => pause.TaskId == task.Id, cancellationToken))
                        && (task.ClosedAt is null || await IsClosedByAsync(turn.Job, cancellationToken));
        }, cancellationToken);
        if (!isStarted)
            logger.LogInformation("Rule {RuleId} of {Holder} left task {TaskId} alone: what its date started no longer stands", turn.Rule.Id, turn.Rule.Holder, turn.Job.TaskId);

        return isStarted;
    }

    /// <summary>Whether the open task still has the date that <paramref name="started" /> is about for the person with <paramref name="personId" />: as its Due date, unpaused, or as the date they owe an answer by.</summary>
    private async Task<bool> IsStillAwaitedAsync(long personId, RuleDateRun started, CancellationToken cancellationToken)
    {
        (long taskId, DateOnly on) = (started.TaskId, started.On);
        if (started.Date == RuleDate.ReviewDue)
            return await (await owedAnswers.QueryAsync(personId, cancellationToken)).AnyAsync(answer => answer.TaskId == taskId && answer.DueDate == on, cancellationToken);

        return await db.Tasks.AnyAsync(task => task.Id == taskId && task.AssigneeId == personId && task.ClosedAt == null && task.DueDate == on
                                               && !db.OpenDueDatePauses.Any(pause => pause.TaskId == taskId), cancellationToken);
    }

    /// <summary>Whether a Rule of <paramref name="job" /> made the last change of the task's status, which closed it.</summary>
    private async Task<bool> IsClosedByAsync(RunRules job, CancellationToken cancellationToken)
    {
        TaskActivity? last = await FindLastAsync(entry => entry.TaskId == job.TaskId && entry.Kind == ActivityKind.StatusChanged, cancellationToken);
        return last is { RuleId: { } ruleId } && job.RuleIds.Contains(ruleId) && WorkStatusExtensions.CLOSED_NAMES.Contains(last.To);
    }

    /// <summary>Whether <paramref name="rule" /> made the last change of the date <paramref name="started" /> is about, which is no longer as it was then.</summary>
    private async Task<bool> IsMovedByAsync(Rule rule, RuleDateRun started, CancellationToken cancellationToken)
    {
        IReadOnlyList<ActivityKind> kinds = started.Date.Moves();
        TaskActivity? last = await FindLastAsync(entry => entry.TaskId == started.TaskId && kinds.Contains(entry.Kind), cancellationToken);
        return last?.RuleId == rule.Id;
    }

    /// <summary>Whether <paramref name="rule" /> removed the task with <paramref name="taskId" /> from its project, and nobody added it again.</summary>
    private async Task<bool> IsRemovedByAsync(Rule rule, long taskId, CancellationToken cancellationToken)
    {
        TaskActivity? last = await FindLastAsync(
            entry => entry.TaskId == taskId && entry.TargetId == rule.ProjectId && (entry.Kind == ActivityKind.HomeRemoved || entry.Kind == ActivityKind.HomeAdded), cancellationToken);
        return last is { Kind: ActivityKind.HomeRemoved } && last.RuleId == rule.Id;
    }

    /// <summary>The newest entry of a task's history that <paramref name="isMeant" /> holds for; null for none.</summary>
    private Task<TaskActivity?> FindLastAsync(Expression<Func<TaskActivity, bool>> isMeant, CancellationToken cancellationToken) =>
        db.TaskActivities.AsNoTracking().Where(isMeant).OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>A run that was begun, of the Rule as its <see cref="Rule.Version" /> then was.</summary>
    private readonly record struct BegunRun(long RunId, int RuleVersion);

    /// <summary>One action of a run.</summary>
    private readonly record struct RuleStep(RuleTurn Turn, BegunRun Begun, RuleRunAction Action);

    /// <summary>The turn of one Rule in a job.</summary>
    /// <param name="Place">Where the Rule stands among those the job runs, counting from 1.</param>
    /// <param name="Rule">The Rule as the job found it.</param>
    private readonly record struct RuleTurn(RunRules Job, int Place, Rule Rule);

    /// <summary>What one action came to.</summary>
    /// <param name="SkippedFor">Why it was skipped; null for one that was done.</param>
    /// <param name="Note">What the run notes on one that was done; null for nothing.</param>
    private readonly record struct StepOutcome(Refusal? SkippedFor, RuleRunNote? Note);
}
