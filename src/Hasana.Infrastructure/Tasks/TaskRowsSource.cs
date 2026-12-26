using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>The ordered items a task list shows for the caller, with how to reach each item's task and the id of the group it falls in, such as its section or its parent, null when it falls in none.</summary>
internal sealed record TaskRowsSource<TItem>(TaskRowsReader Reader, IQueryable<TItem> Items, Expression<Func<TItem, TaskItem>> Task, Expression<Func<TItem, long?>> GroupId)
{
    /// <summary>Whether the caller is known to be allowed to read the task of every item, as those a project they may read lists.</summary>
    public bool IsAllReadable { get; init; }
}
