namespace Hasana.Application.Rules;

/// <summary>A Rule that was just saved.</summary>
/// <param name="Version">The <see cref="RuleView.Version" /> it has now.</param>
public readonly record struct SavedRule(long Id, int Version);
