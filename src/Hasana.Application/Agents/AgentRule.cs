using Hasana.Application.Changes;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A Rule as an agent reads it: what starts it, the tasks it runs on, what it does in order, and what it misses.</summary>
public sealed record AgentRule
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public required bool IsOn { get; init; }

    /// <summary>How far the Rule works; anything but <see cref="RuleHealth.Works" /> is its Needs fixing mark.</summary>
    public required RuleHealth Health { get; init; }

    /// <summary>What the Rule names and cannot use, in the order of its steps.</summary>
    public required IReadOnlyList<RuleFault> Faults { get; init; }

    public required RuleTrigger Trigger { get; init; }

    /// <summary>The filter a task must pass for the Rule to run; null for none.</summary>
    public required FilterGroup? Conditions { get; init; }

    /// <summary>What the Rule does, in order; the value a private Custom field is set to is left out.</summary>
    public required IReadOnlyList<RuleEffect> Actions { get; init; }

    /// <summary>The Branches the actions end in, in the order they are tried, of which the first that matches runs; empty for none.</summary>
    public required IReadOnlyList<RuleBranchView> Branches { get; init; }

    /// <summary>What the ids in the trigger, conditions and actions, those of the Branches included, are called.</summary>
    public required IReadOnlyList<AgentRuleName> Names { get; init; }

    /// <summary>Whether the Rule runs on subtasks too.</summary>
    public required bool CanRunOnSubtasks { get; init; }

    /// <summary>Whether changes made by other Rules start the Rule too.</summary>
    public required bool CanBeSetOffByRules { get; init; }

    /// <summary>Who saved the Rule last and when.</summary>
    public required LastSave? LastSave { get; init; }

    /// <summary>What the Rule did lately; null when it has no run in the days its runs are kept.</summary>
    public required RecentRuns? Recent { get; init; }

    /// <summary>The Rule <paramref name="rule" /> with what <paramref name="readout" /> holds.</summary>
    public static AgentRule From(RuleView rule, AgentRulesReadout readout)
    {
        IReadOnlyList<AgentRuleName> names = AgentRuleName.ListOf(rule, readout.Rules);
        return new AgentRule
        {
            Id = rule.Id,
            Name = rule.Name,
            IsOn = rule.IsOn,
            Health = rule.Health,
            Faults = rule.Faults,
            Trigger = rule.Trigger,
            Conditions = rule.Conditions,
            Actions = rule.Actions.Select(action => action.ForAgent(names, readout.NamedComments)).ToList(),
            Branches = rule.Branches.Select(branch => branch.ForAgent(names, readout.NamedComments)).ToList(),
            Names = names,
            CanRunOnSubtasks = rule.CanRunOnSubtasks,
            CanBeSetOffByRules = rule.CanBeSetOffByRules,
            LastSave = rule.LastSave,
            Recent = rule.Recent,
        };
    }
}
