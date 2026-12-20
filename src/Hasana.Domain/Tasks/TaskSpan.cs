namespace Hasana.Domain.Tasks;

/// <summary>The days a dated task takes: from its Start date, or its Due date when it has none, to its Due date.</summary>
public readonly record struct TaskSpan(DateOnly Start, DateOnly Due)
{
    /// <summary>The span of a task with these dates; null without a Due date.</summary>
    public static TaskSpan? Of(DateOnly? start, DateOnly? due) => due is { } ends ? new TaskSpan(start ?? ends, ends) : null;

    /// <summary>The span of <paramref name="task" /> as it is now.</summary>
    public static TaskSpan? Of(TaskItem task) => Of(task.StartDate, task.DueDate);
}
