using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;

namespace Hasana.Infrastructure.Extensions;

internal static class ActivityLogExtensions
{
    /// <summary>Records every entry of <paramref name="entries" /> on <paramref name="task" />.</summary>
    public static void Record(this IActivityLog activity, TaskItem task, IEnumerable<ActivityChange> entries)
    {
        foreach (ActivityChange entry in entries)
            activity.Record(task, entry);
    }

    /// <summary>Records on <paramref name="task" /> that clearing its Due date stopped its Repeat, when it did, and answers the entry.</summary>
    public static TaskActivity? RecordRepeatStopped(this IActivityLog activity, TaskItem task, DueDateChange change) =>
        change.DidStopRepeat ? activity.Record(task, new ActivityChange(ActivityKind.RepeatStopped)) : null;

    /// <summary>Records on <paramref name="task" /> that its Start date moved by <paramref name="move" />, when it did, and answers the entry.</summary>
    public static TaskActivity? RecordStartMoved(this IActivityLog activity, TaskItem task, DateMove move) =>
        move.IsMoved ? activity.Record(task, ActivityChange.StartDateMoved(move)) : null;
}
