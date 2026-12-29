using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Extensions;

public static class AssignTaskFormExtensions
{
    /// <summary>Refuses <paramref name="form" />, which accepts a task from an Intake, while it names no Due date.</summary>
    public static Task RequireDueDateAsync(this AssignTaskForm form) =>
        form.DueDate is null ? Task.FromException(new RefusedException(Refusal.IntakeAssignmentNeedsDueDate)) : Task.CompletedTask;
}
