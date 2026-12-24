namespace Hasana.Domain.Reviews;

/// <summary>A lead or Dispatcher's routing of a team review or Decision request to a teammate, and when.</summary>
public readonly record struct ReviewRouting(long TargetId, string TeamName, DateTimeOffset At);
