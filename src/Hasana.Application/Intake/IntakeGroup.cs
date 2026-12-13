namespace Hasana.Application.Intake;

/// <summary>One team's part of an Intake page: the tasks waiting in its Intake, and apart from them those to reassign.</summary>
public sealed record IntakeGroup(long TeamId, string TeamName, IReadOnlyList<IntakeRow> Tasks, IReadOnlyList<ReassignmentRow> ToReassign);
