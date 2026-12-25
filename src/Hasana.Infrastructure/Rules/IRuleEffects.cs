namespace Hasana.Infrastructure.Rules;

/// <summary>Does what the actions of Rules say.</summary>
internal interface IRuleEffects
{
    /// <summary>Does <paramref name="deed" />, whose Rule is the Actor, within an open change; refuses what the Rule may not do and what names something gone.</summary>
    Task ApplyAsync(RuleDeed deed, CancellationToken cancellationToken);
}
