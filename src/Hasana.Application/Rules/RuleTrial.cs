using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a Rule would do with a task.</summary>
/// <param name="TakenIds">The <see cref="RuleBranch.Id" /> of each Branch the task takes, each within the one before it; empty unless <paramref name="Outcome" /> is <see cref="RuleTrialOutcome.Passed" />.</param>
/// <param name="DidMatchNone">Whether there is a further set of Branches of which none matches.</param>
public sealed record RuleTrial(RuleTrialOutcome Outcome, IReadOnlyList<Guid> TakenIds, bool DidMatchNone)
{
    /// <summary>What each action on the route that adds Expected deliverables and is complete would do, in their order.</summary>
    public IReadOnlyList<RuleTrialAddition> Additions { get; init; } = [];

    /// <summary>Whether it is known which steps would run.</summary>
    public bool IsDecided => Outcome is RuleTrialOutcome.Passed or RuleTrialOutcome.NotPassed;

    /// <summary>That the task takes no route, for the reason <paramref name="outcome" /> gives.</summary>
    public static RuleTrial Without(RuleTrialOutcome outcome) => new(outcome, [], DidMatchNone: false);

    /// <summary>That the task takes the Branches and route of <paramref name="way" />, the route null for a Rule without Branches, and the actions on it would add <paramref name="additions" />.</summary>
    public static RuleTrial Of((IEnumerable<RuleBranch> Taken, RuleRoute? Route) way, IReadOnlyList<RuleTrialAddition> additions) =>
        new(RuleTrialOutcome.Passed, way.Taken.Select(branch => branch.Id).ToList(), way.Route?.DidMatchNone == true) { Additions = additions };
}
