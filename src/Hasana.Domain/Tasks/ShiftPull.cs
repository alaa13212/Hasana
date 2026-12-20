using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;

namespace Hasana.Domain.Tasks;

/// <summary>
///     What one dependency asks of its blocked task once its blocking task has moved: the dependency's type, the blocking task's span before and after, and
///     the blocked task's span.
/// </summary>
/// <param name="BlockingBefore">The blocking task's span before the move; null when it had no dates or is newly linked, which only an overlap moves.</param>
public readonly record struct ShiftPull(DependencyType Type, TaskSpan? BlockingBefore, TaskSpan BlockingAfter, TaskSpan Blocked)
{
    /// <summary>
    ///     How many Working days the blocked task moves later under <paramref name="mode" />: none when the blocking task's date that the type ties to did not
    ///     move later; with Maintain buffer as many as that date moved, and at least as many as end the overlap; with Consume buffer, or None, only as many as
    ///     end the overlap.
    /// </summary>
    public int WorkingDays(ShiftMode mode, WorkingCalendar calendar)
    {
        DateOnly after = TiedDate(BlockingAfter);
        if (BlockingBefore is { } span && after <= TiedDate(span))
            return 0;

        int overlap = OverlapDays(calendar);
        return mode == ShiftMode.MaintainBuffer && BlockingBefore is { } before ? Math.Max(overlap, calendar.WorkingDaysBetween(TiedDate(before), after)) : overlap;
    }

    /// <summary>The Working days that end the overlap: the blocked task's date the type ties no earlier than the blocking task's allows.</summary>
    private int OverlapDays(WorkingCalendar calendar)
    {
        (DateOnly blocked, DateOnly earliest) = Type switch
        {
            DependencyType.FinishToStart => (Blocked.Start, calendar.AddWorkingDays(BlockingAfter.Due, 1)),
            DependencyType.StartToStart => (Blocked.Start, BlockingAfter.Start),
            DependencyType.FinishToFinish => (Blocked.Due, BlockingAfter.Due),
            DependencyType.StartToFinish => (Blocked.Due, BlockingAfter.Start),
            _ => throw new ArgumentOutOfRangeException(nameof(Type), Type, "No rule ties this dependency type."),
        };
        if (blocked >= earliest)
            return 0;

        return calendar.WorkingDaysBetween(blocked, earliest) + (calendar.IsWorkingDay(earliest) ? 0 : 1);
    }

    /// <summary>The blocking task's date the type ties the blocked task to: its Due date for finish to start and finish to finish, else its start.</summary>
    private DateOnly TiedDate(TaskSpan span) => Type is DependencyType.FinishToStart or DependencyType.FinishToFinish ? span.Due : span.Start;
}
