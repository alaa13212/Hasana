namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>The Start date and the Due date a new task gets, each null for none.</summary>
internal readonly record struct TaskDays(DateOnly? Start, DateOnly? Due)
{
    /// <summary>These without what has passed on <paramref name="today" />, and without a Start date that has no Due date.</summary>
    public TaskDays From(DateOnly today)
    {
        DateOnly? due = Due >= today ? Due : null;
        return new TaskDays(due is not null && Start >= today ? Start : null, due);
    }
}
