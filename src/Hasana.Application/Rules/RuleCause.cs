using Hasana.Domain.People;

namespace Hasana.Application.Rules;

/// <summary>What sets off Rules: a change <paramref name="SetOffBy" /> made, or a day that came, and the Rules it went through.</summary>
/// <param name="Chain">The ids of the Rules that set each other off since, the last of which made the change itself; empty for a change no Rule made.</param>
/// <param name="Id">What all runs going back to that change have in common; null until the first job for it is queued.</param>
public sealed record RuleCause(Maker SetOffBy, long[] Chain, Guid? Id)
{
    /// <summary>A day that came.</summary>
    public static readonly RuleCause DAY = Of(Maker.HASANA);

    /// <summary>The ids of the Rules that led to the date whose day came, or to the Intake where the Triage target passed; empty when none did, and for any other change.</summary>
    public long[] Earlier { get; init; } = [];

    /// <summary>The ids of every Rule that led here, none of which starts again.</summary>
    public long[] Led => Earlier.Union(Chain).ToArray();

    /// <summary>A change <paramref name="maker" />, no Rule, made.</summary>
    public static RuleCause Of(Maker maker) => new(maker, [], null);

    /// <summary>A change the Rule with <paramref name="ruleId" /> made when this set it off.</summary>
    public RuleCause Through(long ruleId) => this with { Chain = [.. Chain, ruleId] };
}
