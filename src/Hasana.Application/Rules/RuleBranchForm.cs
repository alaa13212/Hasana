using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>One Branch of a Rule, as it is chosen.</summary>
public sealed class RuleBranchForm : IRuleBranch<RuleActionForm, RuleBranchForm>, IConditionedForm
{
    /// <summary>The <see cref="RuleBranch.Position" /> of the saved Branch this one, or the one it is a copy of, was read from; null for a new one.</summary>
    public int? SavedPosition { get; set; }

    /// <summary>Whether every task takes the Branch that no earlier one of its set matches.</summary>
    public bool IsOtherwise { get; set; }

    /// <summary>The filter a task must pass; null for Otherwise and while none is chosen.</summary>
    public FilterGroup? Conditions { get; set; }

    /// <summary>Whether Otherwise has no conditions and any other Branch has some, none of which misses what it compares with.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool HasCompleteConditions => IsOtherwise ? Conditions is null : Conditions is { IsEmpty: false } conditions && (!RuleFilter.IsValid(conditions) || RuleFilter.IsComplete(conditions));

    /// <summary>What the Branch does, in order.</summary>
    public List<RuleActionForm> Actions { get; set; } = new();

    /// <summary>The Branches the Branch ends in, in the order they are tried.</summary>
    public List<RuleBranchForm> Branches { get; set; } = new();

    IReadOnlyList<RuleActionForm> IRuleSteps<RuleActionForm, RuleBranchForm>.Actions => Actions;

    IReadOnlyList<RuleBranchForm> IRuleSteps<RuleActionForm, RuleBranchForm>.Branches => Branches;

    /// <summary>The answers of <paramref name="branch" />, to be changed.</summary>
    public static RuleBranchForm From(RuleBranchView branch) => new()
    {
        SavedPosition = branch.Position,
        IsOtherwise = branch.IsOtherwise,
        Conditions = branch.Conditions?.Copy(),
        Actions = branch.Actions.Select(RuleActionForm.From).ToList(),
        Branches = branch.Branches.Select(From).ToList(),
    };

    /// <summary>A Branch with the same answers that can be changed on its own.</summary>
    public RuleBranchForm Copy() => new()
    {
        SavedPosition = SavedPosition,
        IsOtherwise = IsOtherwise,
        Conditions = Conditions?.Copy(),
        Actions = Actions.Select(action => action.ToEffect() is { } effect ? RuleActionForm.From(effect) : new RuleActionForm()).ToList(),
        Branches = Branches.Select(branch => branch.Copy()).ToList(),
    };

    /// <summary>Whether <paramref name="branch" /> asks and does what this one does.</summary>
    public bool IsAsSaved(RuleBranchView branch) => IsOtherwise == branch.IsOtherwise && RuleFilter.IsSame(Conditions, branch.Conditions) && this.IsDoingAs(branch);
}
