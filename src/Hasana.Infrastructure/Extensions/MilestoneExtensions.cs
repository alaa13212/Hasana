using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class MilestoneExtensions
{
    private static readonly WorkStatus[] REACHED = Enum.GetValues<WorkStatus>().Where(status => status.IsReached()).ToArray();

    /// <summary>The Milestones still open or reached among <paramref name="tasks" />; a Rejected one is dropped.</summary>
    public static IQueryable<TaskItem> WhereStandingMilestone(this IQueryable<TaskItem> tasks) => tasks.Where(task => task.IsMilestone && task.Status != WorkStatus.Rejected);

    /// <summary>The reached ones among <paramref name="milestones" />.</summary>
    public static IQueryable<TaskItem> WhereReached(this IQueryable<TaskItem> milestones) => milestones.Where(task => REACHED.Contains(task.Status));

    /// <summary>The open ones among <paramref name="milestones" />, the next by date first and those with no date last.</summary>
    public static IOrderedQueryable<TaskItem> OpenNextFirst(this IQueryable<TaskItem> milestones) =>
        milestones.Where(task => task.ClosedAt == null).OrderBy(task => task.DueDate == null).ThenBy(task => task.DueDate).ThenBy(task => task.Id);

    /// <summary>Marks each of <paramref name="tasks" /> a Milestone, whose Due date no review pauses any longer; answers the Start date each dropped, by its id.</summary>
    public static async Task<IReadOnlyDictionary<long, DateMove>> MarkMilestonesAsync(this HasanaDbContext db, IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken)
    {
        long[] taskIds = tasks.Select(task => task.Id).ToArray();
        db.DueDatePauses.RemoveRange(await db.OpenDueDatePauses.Where(pause => taskIds.Contains(pause.TaskId)).ToListAsync(cancellationToken));
        return tasks.ToDictionary(task => task.Id, task => task.MarkMilestone());
    }
}
