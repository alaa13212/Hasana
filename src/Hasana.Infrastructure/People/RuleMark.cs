using Hasana.Application.Rules;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The Rule that makes a change, and what set it off.</summary>
internal sealed record RuleMark(long RuleId, RuleCause Cause)
{
    /// <summary>Whether what it does goes back to a day that came.</summary>
    public bool IsStartedByDay => Cause.SetOffBy == Maker.HASANA;
}
