using Hasana.Domain.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>
///     What reading the Cycle time of <paramref name="Completed" /> gave: what those counted took, and when those left out were completed, whose start Hasana did
///     not see. Some are neither.
/// </summary>
internal sealed record CycleTimeReading(IReadOnlyList<CompletedTask> Completed, IReadOnlyList<CycleTime> Times, IReadOnlyList<DateTimeOffset> LeftOut)
{
    /// <summary>The part of each team that had them; empty unless asked for.</summary>
    public IReadOnlyList<CycleTime> Parts { get; init; } = [];
}
