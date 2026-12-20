using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>What a person should see to today.</summary>
public sealed record TodayView(IReadOnlyList<TodayTask> Tasks, IReadOnlyList<TodayAnswer> Answers, IReadOnlyList<TodayIntakeItem> Intake, IReadOnlyList<TodayStatusUpdate> StatusUpdates)
{
    /// <summary>The tasks <paramref name="due" /> by <paramref name="today" />, before the answers, intake and Status updates owed are added.</summary>
    public static TodayView From(IEnumerable<TaskItem> due, DateOnly today) => new(due.Select(task => TodayTask.From(task, today)).ToList(), [], [], []);
}
