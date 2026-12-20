namespace Hasana.Application.MyWork;

/// <summary>What a person should see to today.</summary>
public sealed record TodayView(IReadOnlyList<TodayTask> Tasks, IReadOnlyList<TodayAnswer> Answers, IReadOnlyList<TodayIntakeItem> Intake, IReadOnlyList<TodayStatusUpdate> StatusUpdates);
