using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>A task waiting in an Intake, with who asked for it and who they hoped would do it.</summary>
public sealed record IntakeRow(long Id, string Name, WorkStatus Status, PersonSummary? Requester, PersonSummary? SuggestedAssignee);
