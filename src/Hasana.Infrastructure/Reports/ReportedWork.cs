using Hasana.Application.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report covers: the tasks whose times it tells and the first ask of each review or decision it counts, or in a person's own each ask made of them.</summary>
internal readonly record struct ReportedWork(IQueryable<TaskItem> Tasks, IQueryable<RoundAsk> Asks)
{
    /// <summary>The id of the person who had each task when it was completed; null for whoever had it.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The ids of the teams whose part of each task is told; null to tell of the whole.</summary>
    public IReadOnlyCollection<long>? TeamIds { get; init; }

    /// <summary>The ids of the projects its tasks are grouped by; null for each the caller may read.</summary>
    public IQueryable<long>? ProjectIds { get; init; }

    /// <summary>The groupings that fit it, the one it starts with first, less those by a Custom field.</summary>
    public required IReadOnlyList<ReportGrouping> Groupings { get; init; }
}
