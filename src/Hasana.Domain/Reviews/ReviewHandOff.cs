namespace Hasana.Domain.Reviews;

/// <summary>A reviewer's handing of a deliverable review to a teammate, and when.</summary>
public readonly record struct ReviewHandOff(long FromPersonId, long ToPersonId, DateTimeOffset At);
