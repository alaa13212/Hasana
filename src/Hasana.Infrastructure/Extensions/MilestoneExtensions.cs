using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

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
}
