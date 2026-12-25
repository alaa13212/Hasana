using Hasana.Application.Rules;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The Rule that makes a change, and what set it off.</summary>
internal sealed record RuleMark(long RuleId, RuleCause Cause)
{
    /// <summary>The id of the task a Rule of an Intake runs on, which stays in its hands until its last action; null for a Rule of a project.</summary>
    public long? HeldTaskId { get; init; }

    /// <summary>Whether what it does goes back to a day that came.</summary>
    public bool IsStartedByDay => Cause.SetOffBy == Maker.HASANA;
}
