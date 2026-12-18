namespace Hasana.Application.MyWork;

/// <summary>A review or decision the person owes that is due today or overdue.</summary>
public sealed record TodayAnswer(long TaskId, string Name, OwedKind Kind, DateOnly DueDate, bool IsLate);
