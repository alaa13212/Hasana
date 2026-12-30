using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Extensions;

public static class AssignTaskFormExtensions
{
    /// <summary>Refuses <paramref name="form" />, which accepts a task from an Intake, while it names no person or no Due date.</summary>
    public static Task RequirePersonAndDueDateAsync(this AssignTaskForm form) => form switch
    {
        { PersonId: null } => Task.FromException(new RefusedException(Refusal.MissingPerson)),
        { DueDate: null } => Task.FromException(new RefusedException(Refusal.IntakeAssignmentNeedsDueDate)),
        _ => Task.CompletedTask,
    };
}
