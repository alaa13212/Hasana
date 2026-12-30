using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>One time a <see cref="Rule" /> ran on a task, or was stopped before its first action, with what set it off and what became of each action.</summary>
[Index(nameof(RuleId), nameof(At))]
[Index(nameof(TaskId))]
[Index(nameof(At))]
[Index(nameof(CauseId))]
public sealed class RuleRun
{
    /// <summary>How many days a run is kept.</summary>
    public const int DAYS_KEPT = 30;

    /// <summary>How often the changes of other Rules may start one Rule on one task after one change by anyone else.</summary>
    public const int MAX_SET_OFF_BY_RULES = 5;

    public long Id { get; set; }

    public long RuleId { get; set; }

    public long TaskId { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>What happened to the task.</summary>
    public RuleTriggerKind Trigger { get; set; }

    /// <summary>What sort of Actor made the change that started the Rule; <see cref="ActorKind.Hasana" /> for a day that came and for a Triage target that passed.</summary>
    public ActorKind SetOffByKind { get; set; }

    /// <summary>The id of the person who made that change, or whose agent did; null for none.</summary>
    public long? SetOffById { get; set; }

    /// <summary>The id of the other Rule that made that change; null for none.</summary>
    public long? SetOffByRuleId { get; set; }

    /// <summary>What every run that goes back to one change has in common.</summary>
    public Guid CauseId { get; set; }

    /// <summary>Whether the Rule did nothing, set off by other Rules more than <see cref="MAX_SET_OFF_BY_RULES" /> times.</summary>
    public bool IsStopped { get; set; }

    /// <summary>The Branches the task took; null for a Rule without Branches and for a stopped run.</summary>
    public RuleRoute? Route { get; set; }

    public Rule Rule { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;

    public Person? SetOffBy { get; set; }

    public Rule? SetOffByRule { get; set; }

    /// <summary>What became of each action on the route, by <see cref="RuleEffectBase.Position" />; empty for a stopped run.</summary>
    public List<RuleRunAction> Actions { get; set; } = new();

    /// <summary>The start of the time whose runs are kept at <paramref name="now" />.</summary>
    public static DateTimeOffset KeptSince(DateTimeOffset now) => now.AddDays(-DAYS_KEPT);
}
