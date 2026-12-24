using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reports;

/// <summary>The tasks among <paramref name="Tasks" /> that were last completed from <paramref name="From" /> until just before <paramref name="Until" />.</summary>
internal readonly record struct CompletedWork(IQueryable<TaskItem> Tasks, DateTimeOffset From, DateTimeOffset Until)
{
    /// <summary>The ids of the teams whose part of each task is measured, those they were never with left out; null to measure the whole.</summary>
    public IReadOnlyCollection<long>? TeamIds { get; init; }
}
