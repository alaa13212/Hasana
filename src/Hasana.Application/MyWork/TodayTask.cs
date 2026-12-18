using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>A task of the person's that is late or due today.</summary>
public sealed record TodayTask(long TaskId, string Name, DateOnly DueDate, bool IsLate)
{
    /// <summary><paramref name="task" />, which has a Due date, as seen on <paramref name="today" />.</summary>
    public static TodayTask From(TaskItem task, DateOnly today) => new(task.Id, task.Name, task.DueDate!.Value, task.DueDate < today);
}
