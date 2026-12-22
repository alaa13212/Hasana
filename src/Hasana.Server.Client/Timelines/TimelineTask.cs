using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>A task with a Due date as a Timeline shows it: the days it covers, how they are written and the classes that draw its state.</summary>
/// <param name="Row">The task, whose Due date is set.</param>
public sealed record TimelineTask(TaskRow Row)
{
    /// <summary>The start date and Due date, or the Due date alone, as the reader's language writes them.</summary>
    public string Dates => Row.StartDate is { } start ? $"{start.ToShortDate()} – {Due.ToShortDate()}" : Due.ToShortDate();

    /// <summary>The first day covered: the start date, or the Due date when there is none.</summary>
    public DateOnly Start => Row.StartDate ?? Due;

    /// <summary>The last day covered.</summary>
    public DateOnly Due => Row.DueDate!.Value;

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
}
