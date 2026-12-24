using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report covers: the tasks whose times it tells and the asks it counts.</summary>
internal readonly record struct ReportedWork(IQueryable<TaskItem> Tasks, CountedAsks Asks)
{
    /// <summary>The id of the person who had each task when it was completed; null for whoever had it.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The ids of the teams whose part of each task is told; null to tell of the whole.</summary>
    public IReadOnlyCollection<long>? TeamIds { get; init; }
}
