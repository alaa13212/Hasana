using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Microsoft.AspNetCore.Components.Forms;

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

    /// <summary>The person of <paramref name="form" /> when it was <paramref name="refused" /> for naming none; nothing otherwise.</summary>
    public static IEnumerable<(FieldIdentifier Answer, Refusal Reason)> RefusedAnswersOf(this AssignTaskForm form, RefusedException refused) =>
        refused.Reason == Refusal.MissingPerson ? [(FieldIdentifier.Create(() => form.PersonId), refused.Reason)] : [];
}
