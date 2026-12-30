using Hasana.Application.Extensions;
using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The Branches a task took in a run, each within the one before it, as the Rule had them then.</summary>
/// <param name="DidMatchNone">Whether there was a further set of Branches of which none matched.</param>
public sealed record RuleRouteView(IReadOnlyList<RuleRouteStepView> Taken, bool DidMatchNone)
{
    /// <summary>The view of <paramref name="route" />, its conditions read as they were kept.</summary>
    public static RuleRouteView From(RuleRoute route) =>
        new(route.Taken.Select(step => new RuleRouteStepView(RuleStepsExtensions.KindAt(step.Place - 1, step.ConditionsText is null), RuleFilter.Read(step.ConditionsText))).ToList(), route.DidMatchNone);
}

/// <summary>One Branch a task took.</summary>
/// <param name="Conditions">What the task passed; null for Otherwise.</param>
public sealed record RuleRouteStepView(RuleBranchKind Kind, FilterGroup? Conditions);
