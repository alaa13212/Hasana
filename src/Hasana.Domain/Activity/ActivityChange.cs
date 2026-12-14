namespace Hasana.Domain.Activity;

/// <summary>One entry to record in a task's activity history.</summary>
public readonly record struct ActivityChange(ActivityKind Kind, string? From = null, string? To = null, long? TargetId = null, string? Reason = null);
