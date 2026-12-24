namespace Hasana.Application.Rules;

/// <summary>Who saved a Rule and when.</summary>
public sealed record RuleSave(string Name, DateTimeOffset At);
