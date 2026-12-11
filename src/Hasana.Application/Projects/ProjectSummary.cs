using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project in the workspace, as a list of projects shows it.</summary>
public sealed record ProjectSummary(long Id, string Name, ProjectKind Kind, long TeamId, string TeamName);
