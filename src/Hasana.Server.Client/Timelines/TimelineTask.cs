using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>A task with a Due date as a Timeline shows it: the days it covers, how they are written, the classes that draw its state and how it may be dragged.</summary>
/// <param name="Row">The task, whose Due date is set.</param>
/// <param name="Rights">What the reader may do to its dates; null when nobody may change them, or when they were not read.</param>
public sealed record TimelineTask(TaskRow Row, TaskDateRights? Rights)
{
    /// <summary>The start date; null when the task has a Due date alone.</summary>
    public DateOnly? StartDate { get; private init; } = Row.StartDate;

    /// <summary>The last day covered.</summary>
    public DateOnly Due { get; private init; } = Row.DueDate!.Value;

    /// <summary>The first day covered: the start date, or the Due date when there is none.</summary>
    public DateOnly Start => StartDate ?? Due;

    /// <summary>The start date and Due date, or the Due date alone, as the reader's language writes them.</summary>
    public string Dates => StartDate is { } start ? $"{start.ToShortDate()} – {Due.ToShortDate()}" : Due.ToShortDate();

    /// <summary>Whether the reader may give the task a start date or change the one it has.</summary>
    public bool CanMoveStart => Rights is { CanChangeStart: true };

    /// <summary>What saves the days a drag moved the task to; null when it moved none.</summary>
    public ChangeDatesForm? Change => StartDate == Row.StartDate && Due == Row.DueDate
        ? null
        : new ChangeDatesForm
        {
            TaskId = Row.Id,
            Start = StartDate == Row.StartDate ? null : new DateUpdate(StartDate),
            Due = Due == Row.DueDate ? null : new DateUpdate(Due),
        };

    /// <summary>The classes that draw a milestone, reached or not, and a late, paused or completed task.</summary>
    public string Class
    {
        get
        {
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

    /// <summary>The edges of the bar on <paramref name="scale" />, or the middle of the Due date for a milestone.</summary>
    public TimelineEdges EdgesOn(TimelineScale scale) =>
        Row.IsMilestone ? new TimelineEdges(scale.MiddleOf(Due), scale.MiddleOf(Due)) : new TimelineEdges(scale.StartOf(Start), scale.EndOf(Due));

    /// <summary>Whether the task starts or is due too far from today for <paramref name="scale" /> to reach.</summary>
    public bool IsBeyond(TimelineScale scale) => !scale.IsInReach(Start) || !scale.IsInReach(Due);

    /// <summary>Whether the reader may drag the bar on <paramref name="scale" />: they may change its dates and all of it is on the chart.</summary>
    public bool CanMoveOn(TimelineScale scale) => Rights is { CanChange: true } && !IsBeyond(scale);

    /// <summary>The task where <paramref name="drag" /> takes it on <paramref name="scale" />: on the chart, with neither edge past the other.</summary>
    public TimelineTask MovedBy(TimelineDrag drag, TimelineScale scale)
    {
        int earliest = scale.FirstInReach.DayNumber - Start.DayNumber;
        int latest = scale.LastInReach.DayNumber - Due.DayNumber;
        int length = Due.DayNumber - Start.DayNumber;
        return drag.Grip switch
        {
            TimelineGrip.Start => WithStartMoved(Math.Clamp(drag.Days, earliest, length)),
            TimelineGrip.Due => this with { Due = Due.AddDays(Math.Clamp(drag.Days, -length, latest)) },
            _ => MovedWhole(Math.Clamp(drag.Days, earliest, latest)),
        };
    }

    private TimelineTask WithStartMoved(int days) => days == 0 ? this : this with { StartDate = Start.AddDays(days) };

    private TimelineTask MovedWhole(int days) => this with { StartDate = StartDate?.AddDays(days), Due = Due.AddDays(days) };
}
