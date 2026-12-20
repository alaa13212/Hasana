namespace Hasana.Application.MyWork;

/// <summary>A Status update the person owes for a Delivery project that is due today or late.</summary>
public sealed record TodayStatusUpdate(long ProjectId, string ProjectName, DateOnly DueDate, bool IsLate);
