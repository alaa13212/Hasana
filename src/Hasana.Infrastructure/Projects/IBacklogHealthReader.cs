using Hasana.Application.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Counts a Backlog's health as it is now.</summary>
internal interface IBacklogHealthReader
{
    /// <summary>The health of a Backlog the caller may read.</summary>
    Task<BacklogHealth> ReadAsync(long projectId, CancellationToken cancellationToken);
}
