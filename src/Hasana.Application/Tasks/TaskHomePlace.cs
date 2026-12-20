namespace Hasana.Application.Tasks;

/// <summary>A project a task lives in, by its id and name, and the section it sits in there, null for none.</summary>
/// <param name="IsInherited">Whether the task lives there only because a task above it does.</param>
public readonly record struct TaskHomePlace(long ProjectId, string ProjectName, long? SectionId, string? SectionName, bool IsInherited);
