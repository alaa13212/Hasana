using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.CalendarViews;

/// <summary>A task typed in a Calendar view, which <paramref name="Form" /> adds.</summary>
public sealed record CalendarNewTask(QuickAddForm Form)
{
    /// <summary>The name of the project it goes in, where the calendar shows tasks of several; null for the project shown.</summary>
    public string? ProjectName { get; init; }

    /// <summary>The row of the task while it is still being added by <paramref name="me" />, told from the others by <paramref name="id" />, which is below zero.</summary>
    public TaskRow RowOf(long id, SignedInPerson? me) =>
        TaskRow.BeingAdded(id, Form.Name.Trim()).AssignedTo(me is null ? null : PersonSummary.Named(me.Id, me.Name), null).Dated(null, Form.OwnDueDate);
}
