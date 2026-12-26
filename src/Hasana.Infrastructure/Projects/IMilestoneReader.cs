using Hasana.Application.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads how a project stands on the Milestones it owns.</summary>
internal interface IMilestoneReader
{
    /// <summary>How many Milestones the project with <paramref name="projectId" /> owns, Rejected ones aside, and how many of them are reached, counting those the caller may not read.</summary>
    Task<MilestoneCount> CountAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>The Milestones the Overview of the project with <paramref name="projectId" /> shows, Rejected ones aside. The caller has made sure that the reader may read the project, and so its Milestones.</summary>
    Task<ProjectMilestones> ReadAsync(long projectId, CancellationToken cancellationToken);
}
