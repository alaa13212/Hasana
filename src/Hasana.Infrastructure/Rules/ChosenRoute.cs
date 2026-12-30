using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What a Rule is to do with one task.</summary>
/// <param name="Route">The Branches the task takes; null for a Rule without Branches.</param>
/// <param name="Actions">The actions on the way, in order.</param>
internal sealed record ChosenRoute(RuleRoute? Route, IReadOnlyList<RuleAction> Actions);
