using Hasana.Application.Changes;
using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Domain;
using Hasana.Domain.Rules;
using System.Text.Json.Serialization;

namespace Hasana.Application.Rules;

/// <summary>A Rule with what starts it, the tasks it runs on, what it does, in order, and the Branches that ends in.</summary>
public sealed record RuleView(long Id, string Name, bool IsOn, RuleTrigger Trigger, IReadOnlyList<RuleEffect> Actions) : INamed, IRuleSteps<RuleEffect, RuleBranchView>, IConditioned
{
    /// <summary>The filter a task must pass for the Rule to run; null for none.</summary>
    public FilterGroup? Conditions { get; init; }

    /// <summary>The Branches the actions end in, in the order they are tried; empty for none.</summary>
    public IReadOnlyList<RuleBranchView> Branches { get; init; } = [];

    /// <summary>Whether the Rule runs on subtasks too: those of its project's tasks, or those that land in its Intake.</summary>
    public bool CanRunOnSubtasks { get; init; }

    /// <summary>Whether changes made by other Rules start the Rule too.</summary>
    public bool CanBeSetOffByRules { get; init; }

    /// <summary>Which save of the Rule this is.</summary>
    public int Version { get; init; }

    /// <summary>Who saved the Rule last and when; null where that is not asked for.</summary>
    public LastSave? LastSave { get; init; }

    /// <summary>What the Rule did lately; null when it has no run, stopped ones included, in the days its runs are kept.</summary>
    public RecentRuns? Recent { get; init; }

    /// <summary>What the Rule names and cannot use, in the order of its steps; empty where that is not asked for.</summary>
    public IReadOnlyList<RuleFault> Faults { get; init; } = [];

    /// <summary>How far the Rule works, as <see cref="Faults" /> say.</summary>
    [JsonIgnore]
    public RuleHealth Health => RuleFault.HealthOf(Faults);

    /// <summary>The filters of the Rule and of its Branches, read from the top.</summary>
    public IReadOnlyList<FilterGroup> AllConditions() => ConditionedParts().Select(part => part.Conditions).OfType<FilterGroup>().ToList();

    /// <summary>The Rule itself and each of its Branches.</summary>
    public IEnumerable<IConditioned> ConditionedParts() => this.BranchesInside().Prepend<IConditioned>(this);

    /// <summary>The view once the Rule is switched on, or off.</summary>
    public RuleView Switched(bool isOn) => this with { IsOn = isOn };

    /// <summary>A copy named <paramref name="name" />, switched off, before the server answers.</summary>
    public RuleView CopyAs(long id, string name) => this with { Id = id, Name = name, IsOn = false, LastSave = null, Recent = null };

    /// <summary>The view of <paramref name="rule" />, read with its actions, without who saved it or its runs.</summary>
    public static RuleView From(Rule rule) => From(rule, new RuleReadout(RuleFilters.Of(rule), null));

    /// <summary>The view of <paramref name="rule" />, read with its actions and who saved it last, or with the part of a project template that does what it does.</summary>
    public static RuleView From(Rule rule, RuleReadout readout) =>
        readout.Part is { } part
            ? Read(rule, readout) with { Id = part.Id, IsOn = part.IsOn, Version = part.Version, LastSave = new LastSave(part.SavedBy.Name, part.SavedAt) }
            : Read(rule, readout);

    private static RuleView Read(Rule rule, RuleReadout readout) =>
        new(rule.Id, rule.Name, rule.IsOn, rule.Trigger, readout.ActionsOf(rule, null))
        {
            Conditions = readout.Filters.OnlyIf,
            Branches = RuleBranchView.ListOf(rule, readout),
            CanRunOnSubtasks = rule.CanRunOnSubtasks,
            CanBeSetOffByRules = rule.CanBeSetOffByRules,
            Version = rule.Version,
            LastSave = rule.SavedBy is { } person ? new LastSave(person.Name, rule.SavedAt) : null,
            Recent = readout.Recent,
            Faults = readout.Faults ?? [],
        };
}
