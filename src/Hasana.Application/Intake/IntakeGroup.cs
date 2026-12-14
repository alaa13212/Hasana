namespace Hasana.Application.Intake;

/// <summary>One team's part of an Intake page: the tasks waiting in its Intake, those to reassign, and for triagers each member's load against capacity.</summary>
public sealed record IntakeGroup(
    long TeamId,
    string TeamName,
    IReadOnlyList<IntakeRow> Tasks,
    IReadOnlyList<ReassignmentRow> ToReassign,
    IReadOnlyList<MemberLoad>? Members = null,
    int MemberCapacity = 0);
