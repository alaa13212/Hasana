namespace Hasana.Application.Tasks;

/// <summary>A project a task lives in and the section it sits in there, null for none.</summary>
/// <param name="CanEdit">Whether the caller works on the project's team's projects.</param>
/// <param name="IsInherited">Whether a subtask lives there only because a task above it does; it then sits in no section there.</param>
public sealed record TaskHomeView(long ProjectId, string ProjectName, long? SectionId, string? SectionName, bool CanEdit, bool IsInherited = false);
