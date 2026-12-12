using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;

namespace Hasana.Infrastructure.Extensions;

internal static class ActivityLogExtensions
{
    /// <summary>Makes <paramref name="move" /> on <paramref name="task" />, recording it in the task's history.</summary>
    public static void MoveStatus(this IActivityLog activity, TaskItem task, StatusMove move)
    {
        if (move.Status != task.Status)
            activity.Record(task, new ActivityChange(ActivityKind.StatusChanged, task.Status.ToString(), move.Status.ToString()));

        task.SetStatus(move.Status, move.At);
    }
}
