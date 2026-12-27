using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A dependency as a Timeline draws it, by the ids of its two tasks, both of which have dates.</summary>
/// <param name="IsInConflict">Whether both tasks are open and their dates break the dependency.</param>
public sealed record DependencyLine(long BlockingTaskId, long BlockedTaskId, DependencyType Type, bool IsInConflict)
{
    /// <summary>The line of <paramref name="link" />.</summary>
    public static DependencyLine From(Dependency link, bool isInConflict) => new(link.BlockingTaskId, link.BlockedTaskId, link.Type, isInConflict);

    /// <summary>The line of <paramref name="rows" />, in conflict when both are open and their dates break the dependency on <paramref name="calendar" />.</summary>
    public static DependencyLine Between(LinkedRows rows, WorkingCalendar calendar)
    {
        (TaskRow blocking, TaskRow blocked, DependencyType type) = rows;
        bool isInConflict = !blocking.Status.IsClosed() && !blocked.Status.IsClosed()
            && TaskSpan.Of(blocking.StartDate, blocking.DueDate) is { } first && TaskSpan.Of(blocked.StartDate, blocked.DueDate) is { } second
            && new ShiftPull(type, null, first, second).IsOverlapping(calendar);
        return new DependencyLine(blocking.Id, blocked.Id, type, isInConflict);
    }
}
