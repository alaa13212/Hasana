using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What a Rule is to do with one task.</summary>
/// <param name="Route">The Branches the task takes, as a run keeps them; null for a Rule without Branches. <paramref name="Taken" /> holds the same ones as the Rule has them.</param>
/// <param name="Actions">The actions on the way, in order.</param>
internal sealed record ChosenRoute(RuleRoute? Route, IReadOnlyList<RuleAction> Actions, IReadOnlyList<RuleBranch> Taken);
