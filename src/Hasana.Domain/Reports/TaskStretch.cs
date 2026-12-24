namespace Hasana.Domain.Reports;

/// <summary>A time during which a task stood as <paramref name="Standing" /> says.</summary>
public readonly record struct TaskStretch(DateTimeOffset From, DateTimeOffset To, TaskStanding Standing);
