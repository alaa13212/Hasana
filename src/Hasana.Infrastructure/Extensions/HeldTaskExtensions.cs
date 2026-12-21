using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Extensions;

/// <summary>The tasks a Workload row counts.</summary>
internal static class HeldTaskExtensions
{
    /// <summary>The open tasks with a Due date assigned to a person in a team, whether or not that person is still active.</summary>
    public static IQueryable<TaskItem> WhereAssignedAndDated(this IQueryable<TaskItem> tasks) =>
        tasks.Where(task => task.ClosedAt == null && task.DueDate != null && task.AssigneeId != null && task.AssigneeTeamId != null);

    /// <summary>The open tasks with a Due date assigned to an active person in a team.</summary>
    public static IQueryable<TaskItem> WhereHeld(this IQueryable<TaskItem> tasks) =>
        tasks.WhereAssignedAndDated().Where(task => task.Assignee!.DeactivatedAt == null);
}
