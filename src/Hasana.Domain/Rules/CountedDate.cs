namespace Hasana.Domain.Rules;

/// <summary>The value <paramref name="On" /> of a date that Rules count days from, on the task with <paramref name="TaskId" />.</summary>
public readonly record struct CountedDate(long TaskId, DateOnly On);
