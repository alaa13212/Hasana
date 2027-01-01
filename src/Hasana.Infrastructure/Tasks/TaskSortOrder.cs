using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>How a page orders its tasks: the sort, whether it is reversed and, for a sort by a Custom field, that field.</summary>
internal readonly record struct TaskSortOrder(TaskSort Sort, bool IsDescending)
{
    /// <summary>The Custom field of a <see cref="TaskSort.Field" /> sort; null for any other.</summary>
    public SortField? Field { get; init; }
}

/// <summary>A Custom field that tasks are ordered by.</summary>
internal readonly record struct SortField(long Id, CustomFieldKind Kind);
