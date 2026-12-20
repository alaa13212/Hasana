using Hasana.Domain.Calendar;

namespace Hasana.Application.Workload;

/// <summary>A move of a task on a team's or a portfolio's Workload: its dates by some days, its assignee to a member of a team, or both.</summary>
public sealed class WorkloadMoveForm
{
    /// <summary>The most days a move takes a task's dates.</summary>
    public const int MAX_DAYS = WorkloadQuery.MAX_WEEKS * WorkingCalendar.DAYS_IN_WEEK;

    /// <summary>The team or portfolio whose Workload the task is moved on.</summary>
    public WorkloadScope Scope { get; set; }

    public long TaskId { get; set; }

    /// <summary>The days both dates move by, later when positive; 0 keeps them.</summary>
    public int Days { get; set; }

    /// <summary>The member to assign and the team of theirs to assign in; null keeps the assignee.</summary>
    public WorkloadSeat? Seat { get; set; }
}
