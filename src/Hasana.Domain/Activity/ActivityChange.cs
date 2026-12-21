using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Activity;

/// <summary>One entry to record in a task's activity history.</summary>
public readonly record struct ActivityChange(ActivityKind Kind, string? From = null, string? To = null, long? TargetId = null, string? Reason = null)
{
    /// <summary>The entry for a Start date that moved by <paramref name="move" />.</summary>
    public static ActivityChange StartDateMoved(DateMove move) => new(ActivityKind.StartDateChanged, move.From.ToIsoDate(), move.To.ToIsoDate());

    /// <summary>The entry for a change by hand of <paramref name="task" />'s Due date, or a Milestone's plain date, by <paramref name="move" />.</summary>
    public static ActivityChange DueDateMoved(TaskItem task, DateMove move) =>
        new(task.IsMilestone ? ActivityKind.MilestoneDateChanged : ActivityKind.DueDateChanged, move.From.ToIsoDate(), move.To.ToIsoDate());
}
