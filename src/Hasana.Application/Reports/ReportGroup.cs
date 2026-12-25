using Hasana.Domain.Reports;

namespace Hasana.Application.Reports;

/// <summary>The tasks and the reviews and decisions that one row of a grouped Report counts.</summary>
public readonly record struct ReportGroup(ReportRowKey Key, string? Name, IReadOnlyCollection<CycleTime> Tasks, IReadOnlyCollection<CountedAsk> Reviews);
