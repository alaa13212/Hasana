using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>The task at the other end of a dependency, by its id and name, and whether it is open.</summary>
/// <param name="IsReadable">Whether the reader may read the task, without which a view of it shows only whether it is open.</param>
public readonly record struct DependencySide(long TaskId, string Name, DependencyType Type, bool IsOpen, bool IsReadable);
