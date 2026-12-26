using Hasana.Application.Rules;
using Hasana.Domain.Rules;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>The Rules of a project or an Intake as an agent reads them, in the order they run.</summary>
/// <param name="HolderName">The name of the project, or of the team whose Intake it is.</param>
/// <param name="IsPaused">Whether the Rules wait, the project being completed.</param>
public sealed record AgentRules(RuleHolder Holder, string HolderName, bool IsPaused, IReadOnlyList<AgentRule> Rules)
{
    /// <summary>What <paramref name="rules" /> say.</summary>
    public static AgentRules From(ProjectRules rules) => new(rules.Holder, rules.HolderName, rules.IsPaused, rules.Rules.Select(rule => AgentRule.From(rule, rules)).ToList());
}
