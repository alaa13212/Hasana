using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The job that runs the Rules started for a task by a change <paramref name="SetOffBy" /> made, or by a day that came.</summary>
/// <param name="RuleIds">The Rules, in the order they run.</param>
/// <param name="ProgressId">The id of the <see cref="RuleProgress" /> that keeps how far the job has come.</param>
public sealed record RunRules(long TaskId, long[] RuleIds, Maker SetOffBy, Guid ProgressId)
{
    /// <summary>The date each Rule started for; empty for Rules a change started.</summary>
    public IReadOnlyList<RuleDateRun> DateRuns { get; init; } = [];
}
