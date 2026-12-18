using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>A review or decision the person owes that is due today or overdue.</summary>
public sealed record TodayAnswer(long TaskId, string Name, OwedKind Kind, DateOnly DueDate, bool IsLate)
{
    /// <summary>What is owed on <paramref name="task" />, not yet marked late.</summary>
    public static TodayAnswer From(TaskItem task, OwedDate owed) => new(task.Id, task.Name, owed.Kind, owed.Date, false);
}
