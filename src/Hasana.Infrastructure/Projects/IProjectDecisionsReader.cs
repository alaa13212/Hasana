using Hasana.Application.Decisions;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the Decisions of a project the caller has been found to read.</summary>
internal interface IProjectDecisionsReader
{
    /// <summary>The <paramref name="count" /> newest Decisions on readable tasks that pass the filters of <paramref name="query" />.</summary>
    Task<IReadOnlyList<ProjectDecision>> ReadAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken);
}
