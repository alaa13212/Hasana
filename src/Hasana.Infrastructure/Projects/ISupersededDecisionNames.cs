using Hasana.Application.Decisions;

namespace Hasana.Infrastructure.Projects;

/// <summary>Names the earlier decisions Recorded decisions supersede as the caller sees them.</summary>
internal interface ISupersededDecisionNames
{
    /// <summary>Names the Recorded decisions with <paramref name="decisionIds" /> and the Decisions of the requests with <paramref name="requestIds" /> as the caller sees them.</summary>
    Task<SupersededNames> ReadAsync(IReadOnlyCollection<long> decisionIds, IReadOnlyCollection<long> requestIds, CancellationToken cancellationToken);
}
