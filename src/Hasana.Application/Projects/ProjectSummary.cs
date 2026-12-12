using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project in the workspace, as a list of projects shows it, with whether the caller pinned it to their side navigation.</summary>
public sealed record ProjectSummary(long Id, string Name, ProjectKind Kind, ProjectVisibility Visibility, long TeamId, string TeamName, bool IsPinned = false);
