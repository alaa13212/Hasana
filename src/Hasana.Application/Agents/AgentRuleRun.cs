using Hasana.Application.People;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Rules;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>One time a Rule ran as an agent reads it: the task, what set the Rule off, which Branches the task took and what became of each action.</summary>
public sealed record AgentRuleRun
{
    public required long Id { get; init; }

    public required DateTimeOffset At { get; init; }

    /// <summary>The id of the task; null for one the agent's person may not read.</summary>
    public required long? TaskId { get; init; }

    /// <summary>The task's name, <see cref="AgentDependency.PRIVATE_NAME" /> for one the agent's person may not read; null for a deleted one.</summary>
    public required string? TaskName { get; init; }

    public required bool IsTaskDeleted { get; init; }

    /// <summary>What happened to the task.</summary>
    public required RuleTriggerKind Trigger { get; init; }

    /// <summary>Who made the change that set the Rule off; null for a day or Triage target that came, and on a task the agent's person may not read.</summary>
    public required ActorSummary? SetOffBy { get; init; }

    /// <summary>Whether the Rule did nothing, set off too often by other Rules after one change.</summary>
    public required bool IsStopped { get; init; }

    /// <summary>The Branches the task took, each within the one before it; null for a Rule that had none, for a stopped run and on a task the agent's person may not read.</summary>
    public required RuleRouteView? Route { get; init; }

    /// <summary>What became of each action, those on a task the agent's person may not read only numbered.</summary>
    public required IReadOnlyList<RuleRunActionView> Actions { get; init; }

    /// <summary>What the ids in the route and the actions are called.</summary>
    public required IReadOnlyList<AgentRuleName> Names { get; init; }

    /// <summary>The run <paramref name="run" />, with what <paramref name="readout" /> holds.</summary>
    public static AgentRuleRun From(RuleRunView run, AgentRuleRunReadout readout)
    {
        IReadOnlyList<AgentRuleName> names = AgentRuleName.ListOf(run, readout);
        return new AgentRuleRun
        {
            Id = run.Id,
            At = run.At,
            TaskId = run.Task.IsReadable ? run.Task.Id : null,
            TaskName = run.Task.IsReadable ? run.Task.Name : AgentDependency.PRIVATE_NAME,
            IsTaskDeleted = run.Task.IsDeleted,
            Trigger = run.Trigger,
            SetOffBy = run.SetOffBy,
            IsStopped = run.IsStopped,
            Route = run.Route,
            Actions = run.Actions.Select(action => action.ForAgent(names, readout.NamedComments)).ToList(),
            Names = names,
        };
    }
}

/// <summary>What is read beside the runs of a Rule: what names the ids in their actions and in the conditions of the Branches taken, and what to show for each stored comment, with what it mentions named.</summary>
public readonly record struct AgentRuleRunReadout(RuleChoices Choices, SearchNames ConditionNames, IReadOnlyDictionary<string, string> NamedComments);
