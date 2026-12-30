using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>One thing a <see cref="Rule" /> does to the task that started it.</summary>
[Index(nameof(RuleId), nameof(Position))]
public sealed class RuleAction : RuleEffectBase, IWorkRecord, IPositioned
{
    public long Id { get; set; }

    public long RuleId { get; set; }

    /// <summary>The <see cref="RuleBranch.Position" /> of the Branch the action is right within; null for one right in the Rule.</summary>
    public int? BranchPosition { get; private init; }

    public Rule Rule { get; set; } = null!;

    /// <summary>An action that does <paramref name="effect" /> in the Branch at <paramref name="branchPosition" />, or right in the Rule for null.</summary>
    public static RuleAction Of(RuleEffect effect, int? branchPosition) => new() { Effect = effect, BranchPosition = branchPosition };
}
