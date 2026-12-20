namespace Hasana.Application.Projects;

/// <summary>When project headlines are counted: the time, the workspace's today and its Backlog completion window in days.</summary>
public readonly record struct HeadlineMoment(DateTimeOffset Now, DateOnly Today, int WindowDays);
