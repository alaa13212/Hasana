using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>An open task whose assignee has left its Assignee team or is deactivated, and who that is.</summary>
public sealed record ReassignmentRow(long Id, string Name, WorkStatus Status, PersonSummary Assignee, string? StatusName = null);
