using Hasana.Application.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Counts a Backlog's health as it is now.</summary>
internal interface IBacklogHealthReader
{
    /// <summary>The health of each of the Backlogs with <paramref name="projectIds" />, which the caller may read, by its id.</summary>
    Task<IReadOnlyDictionary<long, BacklogHealth>> ReadAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken);
}
