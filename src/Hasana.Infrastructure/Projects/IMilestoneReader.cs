using Hasana.Application.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads how projects stand on the Milestones they own.</summary>
internal interface IMilestoneReader
{
    /// <summary>The Milestone progress of each project with an id in <paramref name="projectIds" />, <see cref="MilestoneProgress.None" /> for one that owns none.</summary>
    Task<IReadOnlyDictionary<long, MilestoneProgress>> ReadProgressAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken);

    /// <summary>The Milestones the Overview of the project with <paramref name="projectId" /> shows, of those the caller may read.</summary>
    Task<ProjectMilestones> ReadAsync(long projectId, CancellationToken cancellationToken);
}
