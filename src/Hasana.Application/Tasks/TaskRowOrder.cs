using Hasana.Domain.Projects;

namespace Hasana.Application.Tasks;

/// <summary>The orders in which My Tasks and a person's page put task rows they already hold.</summary>
public static class TaskRowOrder
{
    /// <summary>The orders My Tasks offers, its own first.</summary>
    public static readonly IReadOnlyList<TaskSort> MY_TASKS_SORTS = [TaskSort.Position, TaskSort.Name, TaskSort.Assignee, TaskSort.Status, TaskSort.DueDate, TaskSort.CreatedAt];

    /// <summary>The orders a person's page offers, its own first.</summary>
    public static readonly IReadOnlyList<TaskSort> PERSON_SORTS = MY_TASKS_SORTS.Except([TaskSort.Assignee]).ToList();

    /// <summary><paramref name="sort" /> when it is one of <paramref name="offered" />; else the page's own order.</summary>
    public static TaskSort Among(IReadOnlyList<TaskSort> offered, TaskSort sort) => offered.Contains(sort) ? sort : TaskSort.Position;

    /// <summary><paramref name="rows" /> by <paramref name="sort" />: those without the date or person asked for last, and those alike as they stood.</summary>
    public static IReadOnlyList<T> Sorted<T>(IReadOnlyList<T> rows, TaskSort sort) where T : ITaskRowHolder => sort switch
    {
        TaskSort.Name => rows.OrderBy(row => row.Task.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        TaskSort.Assignee => rows.OrderBy(row => row.Task.Assignee is null).ThenBy(row => row.Task.Assignee?.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Task.Assignee?.Id).ToList(),
        TaskSort.Status => rows.OrderBy(row => row.Task.Status).ToList(),
        TaskSort.DueDate => rows.OrderBy(row => row.Task.DueDate ?? DateOnly.MaxValue).ToList(),
        TaskSort.CreatedAt => rows.OrderBy(row => row.Task.CreatedAt ?? DateTimeOffset.MaxValue).ToList(),
        _ => rows,
    };
}
