using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Timelines;

/// <summary>A task as a Timeline or a Calendar view shows it: the classes that draw its state and, for one with a Due date, the days it covers, how they are written and how it may be dragged.</summary>
/// <param name="Rights">What the reader may do to its dates; null when nobody may change them, or when they were not read.</param>
public sealed record TimelineTask(TaskRow Row, TaskDateRights? Rights = null)
{
    /// <summary>The width of the shortest bar, in pixels.</summary>
    public const int LEAST_BAR_WIDTH = 8;

    /// <summary>How far apart a diamond's left and right corners stand, in pixels.</summary>
    public const int DIAMOND_WIDTH = 18;

    /// <summary>The Due date a drag moved the task to; null while none has.</summary>
    private readonly DateOnly? _movedDue;

    /// <summary>The subtasks the task has to expand; null when it has none.</summary>
    public ParentTask? Parent { get; init; }

    /// <summary>The name of the task this is a subtask of, where it is named; null for a task that is no subtask, or whose parent the reader may not read.</summary>
    public string? ParentName { get; init; }

    /// <summary>Whether the task's parent stands above it on the chart, which one with no Due date does not.</summary>
    public bool IsUnderParent { get; init; }

    /// <summary>Whether the reader may complete or reopen the task where it is shown.</summary>
    public bool CanComplete { get; init; }

    /// <summary>Whether the task stands among those of other projects, where it names <see cref="ProjectName" /> in place of its assignee.</summary>
    public bool IsAcrossProjects { get; init; }

    /// <summary>The reviews or decisions the reader owes on the task that a Calendar view shows in place of the task itself, on their own date; null for the task.</summary>
    public OwedOfKind? Owed { get; private init; }

    /// <summary>Whether what is owed on the task was wanted by a day now past.</summary>
    private bool IsOwedLate { get; init; }

    /// <summary>What tells the task, or what is owed on it, from everything else a calendar shows.</summary>
    public string Key => Owed is { DueDate: { } date } owed ? $"{Row.Id.ToInvariantString()}-{owed.Kind.ToString().ToLowerInvariant()}-{date.ToIsoDate()}" : Row.Id.ToInvariantString();

    /// <summary>Whether the task has a Due date, or what is owed on it a date, without which it has no place on a Timeline's chart or in a Calendar view.</summary>
    public bool IsDated => Row.DueDate is not null || Owed is not null;

    /// <summary>Whether the task's dates are changed in another project: on a Timeline, one that is in other projects only; in a Calendar view, one that another project owns.</summary>
    public bool IsOutside { get; init; }

    /// <summary>The name of the project a task of others, or one among those of other projects, is in; null for one the project shown lists, or when the reader may read none it is in.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The id of the project named by <see cref="ProjectName" /> of a task among those of other projects; null for none.</summary>
    public long? ProjectId { get; private init; }

    /// <summary>The start date; null when the task has a Due date alone.</summary>
    public DateOnly? StartDate { get; private init; } = Row.StartDate;

    /// <summary>The last day covered.</summary>
    public DateOnly Due
    {
        get => _movedDue ?? Row.DueDate!.Value;
        private init => _movedDue = value;
    }

    /// <summary>The first day covered: the start date, or the Due date when there is none.</summary>
    public DateOnly Start => StartDate ?? Due;

    /// <summary>The start date and Due date, or the Due date alone.</summary>
    public DateRange Dates => new(StartDate, Due);

    /// <summary>Whether the reader may give the task a start date or change the one it has.</summary>
    public bool CanMoveStart => Rights is { CanChangeStart: true };

    /// <summary>Whether the reader may drag the undated task onto a day: they may change its dates here, and its team has committed to it.</summary>
    public bool CanSchedule => CanMove && !Row.IsInIntake;

    /// <summary>Whether the reader may change the task's dates here.</summary>
    public bool CanMove => Rights is { CanChange: true } && !IsOutside;

    /// <summary>Whether the task runs for longer than <see cref="TimelineScale.MAX_YEARS" />.</summary>
    public bool IsTooLong => Start.Year + TimelineScale.MAX_YEARS <= DateOnly.MaxValue.Year && Start.AddYears(TimelineScale.MAX_YEARS) < Due;

    /// <summary>The classes that draw a milestone, reached or not, a late, paused or completed task, and what is owed on one.</summary>
    public string Class
    {
        get
        {
            if (Owed is not null)
                return IsOwedLate ? "is-owed is-late" : "is-owed";

            bool isReached = Row.IsMilestone && Row.Status.IsReached();
            (bool Is, string Class)[] states =
            [
                (Row.IsMilestone, "is-milestone"),
                (isReached, "is-reached"),
                (Row.IsLate, "is-late"),
                (Row.IsPaused, "is-paused"),
                (Row.Status.IsClosed() && !isReached, "is-completed"),
            ];
            return string.Join(' ', states.Where(state => state.Is).Select(state => state.Class));
        }
    }

    /// <summary>The task <paramref name="shown" /> as a calendar across projects shows it.</summary>
    public static TimelineTask From(CalendarTaskView shown) => new(shown.Task, shown.DateRights)
    {
        ParentName = shown.ParentName,
        ProjectId = shown.ProjectId,
        ProjectName = shown.ProjectName,
        IsAcrossProjects = true,
        CanComplete = shown.CanChange,
    };

    /// <summary>The task <paramref name="added" />, still being added under <paramref name="id" />, as a calendar across projects shows it.</summary>
    public static TimelineTask From(AddedTask added, long id) => new(added.RowAs(id)) { ProjectId = added.Form.ProjectId, ProjectName = added.ProjectName, IsAcrossProjects = true, CanComplete = true };

    /// <summary>What the reader owes on a task by one day, which nobody moves.</summary>
    public static TimelineTask From(OwedOnDay owed) => new(owed.OnTask.Task)
    {
        ParentName = owed.OnTask.ParentName,
        ProjectId = owed.OnTask.ProjectId,
        ProjectName = owed.OnTask.ProjectName,
        IsAcrossProjects = true,
        Owed = owed.Owed,
        StartDate = null,
        Due = owed.Owed.DueDate!.Value,
        IsOwedLate = owed.IsLate,
    };

    /// <summary>The task as <paramref name="row" /> has it, what is owed on it staying on its own date.</summary>
    public TimelineTask With(TaskRow row) => this with { Row = row, StartDate = Owed is null ? row.StartDate : null };

    /// <summary>The edges of the bar on <paramref name="scale" />, or the middle of the Due date for a milestone.</summary>
    public TimelineEdges EdgesOn(TimelineScale scale) =>
        Row.IsMilestone ? new TimelineEdges(scale.MiddleOf(Due), scale.MiddleOf(Due)) : new TimelineEdges(scale.StartOf(Start), scale.EndOf(Due));

    /// <summary>The outermost points of the bar or diamond as drawn on <paramref name="scale" />, where dependency lines end.</summary>
    public TimelineEdges EndsOn(TimelineScale scale)
    {
        TimelineEdges edges = EdgesOn(scale);
        return Row.IsMilestone ? new TimelineEdges(edges.Left - DIAMOND_WIDTH / 2, edges.Right + DIAMOND_WIDTH / 2) : edges with { Right = Math.Max(edges.Right, edges.Left + LEAST_BAR_WIDTH) };
    }

    /// <summary>Whether the task starts or is due too far from today for <paramref name="scale" /> to reach.</summary>
    public bool IsBeyond(TimelineScale scale) => !scale.IsInReach(Start) || !scale.IsInReach(Due);

    /// <summary>Whether the reader may drag the bar on <paramref name="scale" />: they may change its dates and all of it is on the chart.</summary>
    public bool CanMoveOn(TimelineScale scale) => CanMove && !IsBeyond(scale);

    /// <summary>The task where <paramref name="drag" /> takes it on <paramref name="scale" />: on the chart, with neither edge past the other.</summary>
    public TimelineTask MovedBy(TimelineDrag drag, TimelineScale scale)
    {
        int earliest = Math.Min(0, scale.FirstInReach.DayNumber - Start.DayNumber);
        int latest = Math.Max(0, scale.LastInReach.DayNumber - Due.DayNumber);
        int length = Due.DayNumber - Start.DayNumber;
        return drag.Grip switch
        {
            TimelineGrip.Start => WithStartMoved(Math.Clamp(drag.Days, earliest, length)),
            TimelineGrip.Due => this with { Due = Due.AddDays(Math.Clamp(drag.Days, -length, latest)) },
            _ => MovedWhole(Math.Clamp(drag.Days, earliest, latest)),
        };
    }

    /// <summary>The task let go on <paramref name="day" />: due then when it has no Due date, else moved as a whole by as many days as that is from <paramref name="heldDay" />, both counted from the first day of year 1.</summary>
    public TimelineTask MovedOnto(int day, int? heldDay)
    {
        if (!IsDated)
            return this with { Due = DateOnly.FromDayNumber(day) };

        return MovedWhole(Math.Clamp(day - (heldDay ?? day), -Start.DayNumber, DateOnly.MaxValue.DayNumber - Due.DayNumber));
    }

    /// <summary>The task as a Calendar view shows it, its dates left to the project that owns it when that is another one.</summary>
    public TimelineTask LeftToItsOwner() => this with { IsOutside = Rights is { IsOfAnotherProject: true } };

    /// <summary>What saves the task on the days a drag brought it to when it stands as <paramref name="current" /> says; null when it is on them already, or on those the drag took it from.</summary>
    public ChangeDatesForm? ChangeFrom(TaskRow current) => IsOnDatesOf(current) || IsOnDatesOf(Row)
        ? null
        : new ChangeDatesForm
        {
            TaskId = Row.Id,
            Start = StartDate == current.StartDate ? null : new DateUpdate(StartDate),
            Due = Due == current.DueDate ? null : new DateUpdate(Due),
        };

    private bool IsOnDatesOf(TaskRow row) => StartDate == row.StartDate && Due == row.DueDate;

    private TimelineTask WithStartMoved(int days) => days == 0 ? this : this with { StartDate = Start.AddDays(days) };

    private TimelineTask MovedWhole(int days) => this with { StartDate = StartDate?.AddDays(days), Due = Due.AddDays(days) };
}
