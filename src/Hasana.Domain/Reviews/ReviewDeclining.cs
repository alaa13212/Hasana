namespace Hasana.Domain.Reviews;

/// <summary>A reviewer's declining to review a deliverable, with their reason.</summary>
public readonly record struct ReviewDeclining(long PersonId, string Comment, DateTimeOffset At);
