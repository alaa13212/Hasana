using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>One entry to record in a project's activity history.</summary>
internal readonly record struct ProjectActivityChange(ProjectActivityKind Kind, ProjectVisibility? FromVisibility = null, ProjectVisibility? ToVisibility = null);
