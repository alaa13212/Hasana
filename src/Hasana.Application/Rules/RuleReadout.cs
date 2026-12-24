using Hasana.Application.Filtering;

namespace Hasana.Application.Rules;

/// <summary>What is read beside a Rule.</summary>
/// <param name="Conditions">The Rule's conditions, those that name something gone marked; null for none.</param>
/// <param name="Recent">What the Rule did lately; null for nothing.</param>
public readonly record struct RuleReadout(FilterGroup? Conditions, RecentRuns? Recent);
