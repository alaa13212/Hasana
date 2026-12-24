using Hasana.Domain.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>What the completed tasks of a project took, and when those were completed whose start Hasana did not see.</summary>
internal sealed record CountedWork(IReadOnlyList<CycleTime> Times, IReadOnlyList<DateTimeOffset> LeftOut);
