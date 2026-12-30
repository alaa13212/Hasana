using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Does what the actions of Rules say.</summary>
internal interface IRuleEffects
{
    /// <summary>Does <paramref name="deed" />, whose Rule is the Actor, within an open change; refuses what the Rule may not do and what names something gone. What the run is to note on it, or null.</summary>
    Task<RuleRunNote?> ApplyAsync(RuleDeed deed, CancellationToken cancellationToken);
}
