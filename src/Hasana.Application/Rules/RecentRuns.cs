using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The runs of a Rule, stopped ones included, in the last <see cref="RuleRun.DAYS_KEPT" /> days.</summary>
/// <param name="HasLastSkipped">Whether that last run skipped an action.</param>
public sealed record RecentRuns(DateTimeOffset LastAt, bool HasLastSkipped, int Count)
{
    /// <summary>Whether that last run was stopped before its first action.</summary>
    public bool IsLastStopped { get; init; }

    /// <summary>The runs of which <paramref name="last" />, read with its actions, is the last of <paramref name="count" />.</summary>
    public static RecentRuns From(RuleRun last, int count) => new(last.At, last.Actions.Any(action => action.SkippedFor is not null), count) { IsLastStopped = last.IsStopped };
}
