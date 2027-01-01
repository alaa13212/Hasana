using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Orders rows of tasks by a <see cref="TaskSort" />, falling back to the rows' own order.</summary>
/// <param name="Task">Where a row's task is.</param>
/// <param name="Natural">The order the rows keep when the sort does not decide.</param>
internal sealed record TaskSortKeys<T, TNatural>(Expression<Func<T, TaskItem>> Task, Expression<Func<T, TNatural>> Natural, Expression<Func<T, long>> Id)
{
    /// <summary>
    ///     <paramref name="rows" /> in the order <paramref name="order" /> asks, tasks without the date, person or value last and the most pushed first; ties keep
    ///     the natural order, which a descending <see cref="TaskSort.Position" /> reverses.
    /// </summary>
    public IOrderedQueryable<T> Order(IQueryable<T> rows, TaskSortOrder order)
    {
        (TaskSort sort, bool isDescending) = order;
        if (sort is TaskSort.Position || !Enum.IsDefined(sort) || (sort == TaskSort.Field && order.Field is null))
            return isDescending ? rows.OrderByDescending(Natural).ThenByDescending(Id) : rows.OrderBy(Natural).ThenBy(Id);

        IOrderedQueryable<T> ordered = (sort, isDescending) switch
        {
            (TaskSort.Field, _) => OrderByField(rows, order),
            (TaskSort.Name, false) => rows.OrderBy(Of(task => task.Name.ToLower())),
            (TaskSort.Name, true) => rows.OrderByDescending(Of(task => task.Name.ToLower())),
            (TaskSort.Assignee, false) => rows.OrderBy(Of(task => task.AssigneeId == null)).ThenBy(Of(task => task.Assignee!.Name.ToLower())).ThenBy(Of(task => task.AssigneeId)),
            (TaskSort.Assignee, true) => rows.OrderBy(Of(task => task.AssigneeId == null)).ThenByDescending(Of(task => task.Assignee!.Name.ToLower())).ThenBy(Of(task => task.AssigneeId)),
            (TaskSort.Status, false) => rows.OrderBy(Of(StatusPlace.OF_TASK)),
            (TaskSort.Status, true) => rows.OrderByDescending(Of(StatusPlace.OF_TASK)),
            (TaskSort.CreatedAt, false) => rows.OrderBy(Of(task => task.CreatedAt)).ThenBy(Id),
            (TaskSort.CreatedAt, true) => rows.OrderByDescending(Of(task => task.CreatedAt)).ThenByDescending(Id),
            (TaskSort.DueDate, false) => rows.OrderBy(Of(task => task.DueDate == null)).ThenBy(Of(task => task.DueDate)),
            (TaskSort.DueDate, true) => rows.OrderBy(Of(task => task.DueDate == null)).ThenByDescending(Of(task => task.DueDate)),
            (TaskSort.OriginalDueDate, false) => rows.OrderBy(Of(task => task.OriginalDueDate == null)).ThenBy(Of(task => task.OriginalDueDate)),
            (TaskSort.OriginalDueDate, true) => rows.OrderBy(Of(task => task.OriginalDueDate == null)).ThenByDescending(Of(task => task.OriginalDueDate)),
            (_, false) => rows.OrderByDescending(Of(task => task.PushCount)),
            _ => rows.OrderBy(Of(task => task.PushCount)),
        };
        return ordered.ThenBy(Natural).ThenBy(Id);
    }

    /// <summary><paramref name="rows" /> by their tasks' values for the field of <paramref name="order" />, those without one last.</summary>
    private IOrderedQueryable<T> OrderByField(IQueryable<T> rows, TaskSortOrder order)
    {
        (long id, CustomFieldKind kind) = order.Field!.Value;
        IOrderedQueryable<T> valued = rows.OrderBy(Of(task => !task.FieldValues.Any(value => value.CustomFieldId == id)));
        return kind switch
        {
            CustomFieldKind.Number => By(task => task.FieldValues.Where(value => value.CustomFieldId == id).Select(value => value.Number).FirstOrDefault()),
            CustomFieldKind.Dropdown => By(task => task.FieldValues.Where(value => value.CustomFieldId == id).Select(value => (int?)value.Option!.Position).FirstOrDefault()),
            CustomFieldKind.Date => By(task => task.FieldValues.Where(value => value.CustomFieldId == id).Select(value => value.Date).FirstOrDefault()),
            CustomFieldKind.Duration => By(task => task.FieldValues.Where(value => value.CustomFieldId == id).Select(value => value.Seconds).FirstOrDefault()),
            _ => By(task => task.FieldValues.Where(value => value.CustomFieldId == id).Select(value => value.Text!.ToLower()).FirstOrDefault()),
        };

        IOrderedQueryable<T> By<TKey>(Expression<Func<TaskItem, TKey>> key) => order.IsDescending ? valued.ThenByDescending(Of(key)) : valued.ThenBy(Of(key));
    }

    private Expression<Func<T, TKey>> Of<TKey>(Expression<Func<TaskItem, TKey>> key) =>
        Expression.Lambda<Func<T, TKey>>(Expression.Invoke(key, Task.Body), Task.Parameters);
}
