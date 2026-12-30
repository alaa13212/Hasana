using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>One thing a step of a Rule names.</summary>
/// <param name="ActionPosition">Where the action stands, counting from 1; null for any other step.</param>
/// <param name="Id">The id of the thing; 0 for one the Rule keeps no id of.</param>
public readonly record struct RulePart(RuleStepKind Step, int? ActionPosition, RuleThing Thing, long Id)
{
    /// <summary>Where the Branch whose conditions name the thing stands, counting from 1; null for any other step.</summary>
    public int? BranchPosition { get; init; }

    /// <summary>Nothing yet of the conditions of the Branch at <paramref name="position" />.</summary>
    public static RulePart OfBranch(int position) => Of(RuleStepKind.Branch) with { BranchPosition = position };

    /// <summary>Nothing yet of <paramref name="step" />.</summary>
    public static RulePart Of(RuleStepKind step, int? actionPosition = null) => new(step, actionPosition, default, 0);

    /// <summary>The <paramref name="thing" /> with <paramref name="id" />, named by the same step.</summary>
    public RulePart About(RuleThing thing, long id) => this with { Thing = thing, Id = id };
}
