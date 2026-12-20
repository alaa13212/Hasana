namespace Hasana.Application.Tasks;

/// <summary>A home with the project's name and team and the section's name, and whether it is that of a task above.</summary>
public sealed record TaskHomeEntry(long ProjectId, string ProjectName, long TeamId, long? SectionId, string? SectionName, bool IsInherited);
