using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Tasks;

/// <summary>How a page orders its tasks: the sort and whether it is reversed.</summary>
internal readonly record struct TaskSortOrder(TaskSort Sort, bool IsDescending);
