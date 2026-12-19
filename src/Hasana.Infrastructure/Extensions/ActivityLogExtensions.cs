using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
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

    /// <summary>Records on <paramref name="task" /> the Start date <paramref name="change" /> moved along with the Due date, when it moved it.</summary>
    public static void RecordStartMoved(this IActivityLog activity, TaskItem task, DueDateChange change)
    {
        if (change.DidMoveStart)
            activity.Record(task, new ActivityChange(ActivityKind.StartDateChanged, change.StartFrom.ToIsoDate(), change.StartTo.ToIsoDate()));
    }
}
