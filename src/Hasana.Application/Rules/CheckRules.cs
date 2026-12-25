namespace Hasana.Application.Rules;

/// <summary>The job that looks over the Rules with <paramref name="RuleIds" /> for what they name and is gone, and tells their teams of a Rule that works less than before.</summary>
public sealed record CheckRules(long[] RuleIds);
