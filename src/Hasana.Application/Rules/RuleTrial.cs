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

    /// <summary>This with <paramref name="additions" /> as what the actions on the route would add.</summary>
    public RuleTrial Adding(IReadOnlyList<RuleTrialAddition> additions) => this with { Additions = additions };

    /// <summary>That the task takes no route, for the reason <paramref name="outcome" /> gives.</summary>
    public static RuleTrial Without(RuleTrialOutcome outcome) => new(outcome, [], DidMatchNone: false);

    /// <summary>That the task takes the Branches <paramref name="taken" />, whose route is <paramref name="route" />, null for a Rule without Branches.</summary>
    public static RuleTrial Of(IEnumerable<RuleBranch> taken, RuleRoute? route) => new(RuleTrialOutcome.Passed, taken.Select(branch => branch.Id).ToList(), route?.DidMatchNone == true);
}
