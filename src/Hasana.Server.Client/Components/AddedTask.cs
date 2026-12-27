using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A task on its way from an adding box: what is sent, and whom it is assigned to, if anyone.</summary>
public sealed record AddedTask(QuickAddForm Form, PersonSummary? Assignee)
{
    /// <summary>The task's row until it is added, told from the others by <paramref name="id" />, which is below zero.</summary>
    public TaskRow RowAs(long id) => TaskRow.BeingAdded(id, Form.Name.Trim()).Dated(null, Form.DueDate).AssignedTo(Assignee, null);
}
