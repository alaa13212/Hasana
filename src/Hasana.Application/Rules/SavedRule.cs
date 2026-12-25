using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>A Rule that was just saved.</summary>
/// <param name="Version">The <see cref="RuleView.Version" /> it has now.</param>
public readonly record struct SavedRule(long Id, int Version)
{
    /// <summary><paramref name="rule" /> as it was saved.</summary>
    public static SavedRule From(Rule rule) => new(rule.Id, rule.Version);
}
