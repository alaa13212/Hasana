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
}
