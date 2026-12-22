using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependency as a Timeline draws it, by the ids of its two tasks, both of which have dates.</summary>
/// <param name="IsInConflict">Whether both tasks are open and their dates break the dependency.</param>
public sealed record DependencyLine(long BlockingTaskId, long BlockedTaskId, DependencyType Type, bool IsInConflict)
{
    /// <summary>The line of <paramref name="link" />.</summary>
    public static DependencyLine From(Dependency link, bool isInConflict) => new(link.BlockingTaskId, link.BlockedTaskId, link.Type, isInConflict);
}
