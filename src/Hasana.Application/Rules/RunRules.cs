using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The job that runs the Rules started for a task by <paramref name="Cause" />.</summary>
/// <param name="RuleIds">The Rules, in the order they run.</param>
/// <param name="ProgressId">The id of the <see cref="RuleProgress" /> that keeps how far the job has come.</param>
public sealed record RunRules(long TaskId, long[] RuleIds, RuleCause Cause, Guid ProgressId)
{
    /// <summary>What every run that goes back to the same change has in common.</summary>
    public Guid CauseId => Cause.Id ?? ProgressId;

    /// <summary>What each of <see cref="RuleIds" /> waited for when it was started.</summary>
    public IReadOnlyList<RuleTrigger> Triggers { get; init; } = [];

    /// <summary>The date each Rule started for; empty for Rules a change started.</summary>
    public IReadOnlyList<RuleDateRun> DateRuns { get; init; } = [];

    /// <summary>The Custom fields and Tags whose change started the Rules of people; empty for what else starts one.</summary>
    public IReadOnlyList<RuleSubject> Subjects { get; init; } = [];
}
