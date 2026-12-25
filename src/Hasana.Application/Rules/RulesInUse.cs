namespace Hasana.Application.Rules;

/// <summary>The Rules that use something about to be removed: those of projects the caller may read and of Intakes, in the order of what they belong to and their places, and how many the caller may not read.</summary>
/// <param name="MoreCount">How many Rules the caller may read there are beyond the first <see cref="MAX_NAMED" />.</param>
public sealed record RulesInUse(IReadOnlyList<RuleInUse> Rules, int MoreCount, int HiddenCount)
{
    /// <summary>The most Rules one answer names.</summary>
    public const int MAX_NAMED = 100;

    /// <summary>Whether any Rule uses it.</summary>
    public bool HasAny => Rules.Count + MoreCount + HiddenCount > 0;

    /// <summary>What there is to tell with <paramref name="named" />, the first <see cref="MAX_NAMED" /> of the Rules the caller may read, and how many Rules they may and may not read.</summary>
    public static RulesInUse From(IReadOnlyList<RuleInUse> named, (int Readable, int Hidden) counts) => new(named, Math.Max(0, counts.Readable - named.Count), counts.Hidden);
}
