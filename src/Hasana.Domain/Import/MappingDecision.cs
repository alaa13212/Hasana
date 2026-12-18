namespace Hasana.Domain.Import;

/// <summary>Who decided on a project row, and when.</summary>
public readonly record struct MappingDecision(long PersonId, DateTimeOffset At);
