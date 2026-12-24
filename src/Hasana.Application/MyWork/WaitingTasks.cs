namespace Hasana.Application.MyWork;

/// <summary>The first of a person's tasks that wait on others, the longest waiting first, and how many there are in all.</summary>
public sealed record WaitingTasks(int TotalCount, IReadOnlyList<WaitingTask> Tasks);
