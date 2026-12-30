using Hasana.Application.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What looking for the route of a task found.</summary>
/// <param name="Outcome">Whether there is a route, or else why there is none.</param>
/// <param name="Route">The route; null for none.</param>
internal readonly record struct FoundRoute(RuleTrialOutcome Outcome, ChosenRoute? Route)
{
    /// <summary>That the task takes <paramref name="route" />.</summary>
    public static FoundRoute Of(ChosenRoute route) => new(RuleTrialOutcome.Passed, route);
}
