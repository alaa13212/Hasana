using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a Rule did in the last <see cref="RuleRun.DAYS_KEPT" /> days.</summary>
/// <param name="HasLastSkipped">Whether that last run skipped an action.</param>
public sealed record RecentRuns(DateTimeOffset LastAt, bool HasLastSkipped, int Count);
