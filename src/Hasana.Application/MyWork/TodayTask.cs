namespace Hasana.Application.MyWork;

/// <summary>A task of the person's that is late or due today.</summary>
public sealed record TodayTask(long TaskId, string Name, DateOnly DueDate, bool IsLate);
