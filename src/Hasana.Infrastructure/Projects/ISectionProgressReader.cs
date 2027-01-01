using Hasana.Application.Sections;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the Section progress of a project.</summary>
internal interface ISectionProgressReader
{
    /// <summary>The progress of each named section of <paramref name="project" />, in the project's order, the same for every reader.</summary>
    Task<IReadOnlyList<SectionProgress>> ReadAsync(Project project, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync" />, with the number of tasks the project lists, for a caller who has read the sections and the working day of <paramref name="request" />.</summary>
    Task<ProjectProgress> ReadOnAsync(SectionProgressRequest request, CancellationToken cancellationToken);
}
