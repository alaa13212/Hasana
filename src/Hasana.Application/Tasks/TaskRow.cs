using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as a list shows it: its name, status, how many subtasks it has, who it is assigned to, if anyone, and whether it has a review.</summary>
public sealed record TaskRow(long Id, string Name, WorkStatus Status, int SubtaskCount, PersonSummary? Assignee = null, bool IsReviewed = false);
