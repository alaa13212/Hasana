using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>Two tasks as a list shows them, the second waiting on the first by <paramref name="Type" />.</summary>
public readonly record struct LinkedRows(TaskRow Blocking, TaskRow Blocked, DependencyType Type);
