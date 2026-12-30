using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>An open task whose assignee is not in its Assignee team or is deactivated, and who that is.</summary>
public sealed record ReassignmentRow(long Id, string Name, WorkStatus Status, PersonSummary Assignee, string? StatusName = null)
{
    /// <summary>The row of <paramref name="task" />, which needs its assignee loaded.</summary>
    public static ReassignmentRow From(TaskItem task) => new(task.Id, task.Name, task.Status, PersonSummary.From(task.Assignee!), task.PendingTypeName);
}
