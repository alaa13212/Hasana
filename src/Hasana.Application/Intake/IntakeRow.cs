using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>A task waiting in an Intake, with who asked for it, who they hoped would do it, when they need it, and whether it is past the triage target, and since when it has waited there.</summary>
public sealed record IntakeRow(long Id, string Name, WorkStatus Status, PersonSummary? Requester, PersonSummary? SuggestedAssignee, DateOnly? RequestedDate = null, bool IsPastTriageTarget = false, string? StatusName = null, DateTimeOffset? EnteredAt = null);
