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
    /// <summary>The blocked task's date the type holds back: its start for finish to start and start to start, else its Due date.</summary>
    private DateOnly HeldDate => Type switch
    {
        DependencyType.FinishToStart or DependencyType.StartToStart => Blocked.Start,
        DependencyType.FinishToFinish or DependencyType.StartToFinish => Blocked.Due,
        _ => throw new ArgumentOutOfRangeException(nameof(Type), Type, "No rule ties this dependency type."),
    };

    /// <summary>How many Working days the blocked task moves later under <paramref name="mode" />; 0 when it stays.</summary>
    public int WorkingDays(ShiftMode mode, WorkingCalendar calendar)
    {
        DateOnly after = TiedDate(BlockingAfter);
        if (BlockingBefore is { } span && after <= TiedDate(span))
            return 0;

        int overlap = OverlapDays(calendar);
        return mode == ShiftMode.MaintainBuffer && BlockingBefore is { } before ? Math.Max(overlap, calendar.WorkingDaysBetween(TiedDate(before), after)) : overlap;
    }

    /// <summary>Whether the blocked task's dates break the dependency now: they overlap the blocking task's tied date, which finish to start keeps clear itself.</summary>
    public bool IsOverlapping(WorkingCalendar calendar)
    {
        DateOnly tied = TiedDate(BlockingAfter);
        return HeldDate < tied || Type == DependencyType.FinishToStart && (HeldDate == tied || HeldDate < calendar.AddWorkingDays(tied, 1));
    }

    /// <summary>How many Working days the blocked task overlaps the blocking task's tied date now; 0 when it does not.</summary>
    public int OverlapDays(WorkingCalendar calendar)
    {
        if (!IsOverlapping(calendar))
            return 0;

        DateOnly tied = TiedDate(BlockingAfter);
        DateOnly earliest = Type == DependencyType.FinishToStart ? calendar.AddWorkingDays(tied, 1) : tied;
        return calendar.WorkingDaysBetween(HeldDate, earliest) + (calendar.IsWorkingDay(earliest) ? 0 : 1);
    }

    /// <summary>The blocking task's date the type ties the blocked task to: its Due date for finish to start and finish to finish, else its start.</summary>
    private DateOnly TiedDate(TaskSpan span) => Type is DependencyType.FinishToStart or DependencyType.FinishToFinish ? span.Due : span.Start;
}
