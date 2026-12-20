using Hasana.Application.Decisions;

namespace Hasana.Infrastructure.Projects;

/// <summary>Reads the Decisions of a project the caller has been found to read.</summary>
internal interface IProjectDecisionsReader
{
    /// <summary>
    ///     The <paramref name="count" /> newest Decisions on readable tasks that nothing supersedes and standing Recorded decisions that pass the filters of
    ///     <paramref name="query" />.
    /// </summary>
    Task<IReadOnlyList<ProjectDecisionEntry>> ReadAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken);

    /// <summary>The <paramref name="count" /> newest superseded Decisions on readable tasks and superseded Recorded decisions not withdrawn that pass the filters of <paramref name="query" />.</summary>
    Task<IReadOnlyList<ProjectDecisionEntry>> ReadSupersededAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken);

    /// <summary>How many Decisions <see cref="ReadSupersededAsync" /> finds.</summary>
    Task<int> CountSupersededAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken);

    /// <summary>The <paramref name="count" /> last withdrawn Recorded decisions that pass the filters of <paramref name="query" />.</summary>
    Task<IReadOnlyList<RecordedDecisionSummary>> ReadWithdrawnAsync(ProjectDecisionsQuery query, int count, CancellationToken cancellationToken);

    /// <summary>How many withdrawn Recorded decisions pass the filters of <paramref name="query" />.</summary>
    Task<int> CountWithdrawnAsync(ProjectDecisionsQuery query, CancellationToken cancellationToken);
}
