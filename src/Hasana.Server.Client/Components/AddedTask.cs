using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A task on its way from an adding box: what is sent, and whom it is assigned to, if anyone.</summary>
/// <param name="Typed">The words typed in the box, which it holds again when the task is refused.</param>
public sealed record AddedTask(QuickAddForm Form, PersonSummary? Assignee, string Typed)
{
    /// <summary>The name of the project the task goes in, where it was picked for the task; null for the project shown.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The task's row until it is added, told from the others by <paramref name="id" />, which is below zero.</summary>
    public TaskRow RowAs(long id) => TaskRow.BeingAdded(id, Form.Name.Trim()).Dated(null, Form.OwnDueDate ?? Form.DueDate).AssignedTo(Assignee, null);
}
