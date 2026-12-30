using Hasana.Application.People;
using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>One time a Rule ran or was stopped: the task, what set it off, which Branches the task took and what became of each action.</summary>
/// <param name="SetOffBy">Who made the change that set the Rule off; null for a day or Triage target that came, and on a task the reader may not read.</param>
public sealed record RuleRunView(long Id, DateTimeOffset At, RuleRunTask Task, RuleTriggerKind Trigger, ActorSummary? SetOffBy, IReadOnlyList<RuleRunActionView> Actions)
{
    /// <summary>Whether the Rule did nothing, set off too often by other Rules after one change.</summary>
    public bool IsStopped { get; init; }

    /// <summary>The Branches the task took; null for a Rule that had none, for a stopped run and on a task the reader may not read.</summary>
    public RuleRouteView? Route { get; init; }

    /// <summary>The view of <paramref name="run" />, read with its actions, person and Rule; on a task the reader may not read, only how many actions there were, which were skipped and whether it was stopped.</summary>
    public static RuleRunView From(RuleRun run, RuleRunReadout readout) =>
        new(run.Id, run.At, readout.Task, run.Trigger, readout.Task.IsReadable ? CauseOf(run, readout) : null,
            run.Actions.OrderBy(action => action.Position).Select((action, index) => readout.Task.IsReadable ? RuleRunActionView.From(action) : RuleRunActionView.Untold(action, index + 1)).ToList())
        {
            IsStopped = run.IsStopped,
            Route = readout.Task.IsReadable ? readout.Route : null,
        };

    private static ActorSummary? CauseOf(RuleRun run, RuleRunReadout readout) => run.SetOffByKind switch
    {
        ActorKind.Rule => ActorSummary.OfRule(readout.IsCauseKnown ? run.SetOffByRule : null),
        _ when run.Trigger is RuleTriggerKind.DateComing or RuleTriggerKind.TriageTargetPassed => null,
        _ => ActorSummary.Of(run.SetOffBy, run.SetOffByKind),
    };
}
