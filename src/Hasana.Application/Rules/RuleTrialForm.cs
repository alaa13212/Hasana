using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Rules;

/// <summary>A task to try a Rule on, and the Rule as it stands, saved or not.</summary>
public sealed class RuleTrialForm
{
    public long TaskId { get; set; }

    /// <summary>The Rule, of which only what narrows its tasks and the Expected deliverables it adds count; its trigger and actions may be unfinished.</summary>
    public RuleForm Rule { get; set; } = new();

    /// <inheritdoc cref="RuleForm.HasRoomForBranches" />
    [Complete(Refusal.TooManyRuleBranches)]
    public bool HasRoomForBranches => Rule.HasRoomForBranches;

    /// <inheritdoc cref="RuleForm.HasBranchesWithinLevels" />
    [Complete(Refusal.RuleBranchesTooDeep)]
    public bool HasBranchesWithinLevels => Rule.HasBranchesWithinLevels;

    /// <inheritdoc cref="RuleForm.HasOtherwiseLast" />
    [Complete(Refusal.IncompleteRule)]
    public bool HasOtherwiseLast => Rule.HasOtherwiseLast;
}
