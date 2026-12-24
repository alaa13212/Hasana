using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report covers: the tasks whose times it tells and the asks it counts.</summary>
internal readonly record struct ReportedWork(IQueryable<TaskItem> Tasks, CountedAsks Asks)
{
    /// <summary>The name of the team, project or portfolio it is on; null for a person's own.</summary>
    public string? Name { get; init; }

    /// <summary>The ids of the teams whose part of each task is told; null to tell of the whole.</summary>
    public IReadOnlyCollection<long>? TeamIds { get; init; }
}
