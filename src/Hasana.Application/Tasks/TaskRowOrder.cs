using Hasana.Domain.Projects;

namespace Hasana.Application.Tasks;

/// <summary>The orders in which My Tasks and a person's page put task rows they already hold.</summary>
public static class TaskRowOrder
{
    /// <summary>The orders offered, the page's own first.</summary>
    public static readonly IReadOnlyList<TaskSort> SORTS = [TaskSort.Position, TaskSort.Name, TaskSort.Status, TaskSort.DueDate, TaskSort.CreatedAt];

    /// <summary><paramref name="sort" /> when it is offered; else the page's own order.</summary>
    public static TaskSort Offered(TaskSort sort) => SORTS.Contains(sort) ? sort : TaskSort.Position;

    /// <summary><paramref name="rows" /> by <paramref name="sort" />: those without the date asked for last, and those alike as they stood.</summary>
    public static IReadOnlyList<T> Sorted<T>(IReadOnlyList<T> rows, TaskSort sort) where T : ITaskRowHolder => sort switch
    {
        TaskSort.Name => rows.OrderBy(row => row.Task.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        TaskSort.Status => rows.OrderBy(row => row.Task.Status).ToList(),
        TaskSort.DueDate => rows.OrderBy(row => row.Task.DueDate ?? DateOnly.MaxValue).ToList(),
        TaskSort.CreatedAt => rows.OrderBy(row => row.Task.CreatedAt ?? DateTimeOffset.MaxValue).ToList(),
        _ => rows,
    };
}
