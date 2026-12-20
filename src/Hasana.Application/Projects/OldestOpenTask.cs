namespace Hasana.Application.Projects;

/// <summary>A Backlog's oldest open task, aged in whole days from its creation; <c>TaskId</c> and <c>Name</c> are null when the caller may not read it.</summary>
public sealed record OldestOpenTask(int AgeDays, long? TaskId, string? Name);
