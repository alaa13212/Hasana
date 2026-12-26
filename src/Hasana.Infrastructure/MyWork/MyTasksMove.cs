using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Tasks that move on a person's My Tasks, in the order they keep among themselves.</summary>
/// <param name="TaskIds">The ids of the tasks.</param> <param name="Place">Where the first goes, as when it is moved alone; the others follow it.</param>
internal sealed record MyTasksMove(IReadOnlyList<long> TaskIds, MoveMyTaskForm Place)
{
    /// <summary>Whether a task that is in the section already keeps its place in it.</summary>
    public bool ShouldLeaveThoseIn { get; init; }

    /// <summary>Whether a task marked as back to the person keeps the mark.</summary>
    public bool ShouldKeepBack { get; init; }
}
