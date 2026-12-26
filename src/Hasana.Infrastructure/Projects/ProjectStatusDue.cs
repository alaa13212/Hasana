using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>When the next Status update of the project with <paramref name="ProjectId" /> is due.</summary>
internal readonly record struct ProjectStatusDue(long ProjectId, StatusDue Due);
