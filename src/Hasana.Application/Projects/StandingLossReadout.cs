namespace Hasana.Application.Projects;

/// <summary>How a project names a person: the label of their Project role, or null for none, and whether they are a Required reviewer.</summary>
public readonly record struct StandingLossReadout(string? RoleLabel, bool IsRequiredReviewer);
