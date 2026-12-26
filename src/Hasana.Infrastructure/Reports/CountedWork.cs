using Hasana.Application.Reports;
using Hasana.Domain.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>The tasks and the reviews and decisions of one period.</summary>
internal sealed record CountedWork(IReadOnlyList<CycleTime> Tasks, IReadOnlyList<CountedAsk> Reviews)
{
    /// <summary>The part of each team that had the tasks; empty unless read.</summary>
    public IReadOnlyList<CycleTime> Parts { get; init; } = [];

    /// <summary>The ids of the tasks completed in the period, among them a few not counted, such as those whose start Hasana did not see.</summary>
    public required IReadOnlyList<long> CompletedIds { get; init; }

    /// <summary>The ids of the tasks counted or whose reviews are.</summary>
    public IReadOnlyList<long> TaskIds => Tasks.Select(task => task.TaskId).Concat(Reviews.Select(ask => ask.TaskId)).Distinct().ToList();
}
