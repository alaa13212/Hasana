namespace Hasana.Application.Intake;

/// <summary>One team's part of an Intake page.</summary>
public sealed record IntakeGroup(long TeamId, string TeamName, IReadOnlyList<IntakeRow> Tasks);
