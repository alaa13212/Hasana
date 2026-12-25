namespace Hasana.Application.Rules;

/// <summary>The Rules that use something about to be removed: those of projects the caller may read, in the order of their projects and places, and how many the caller may not read.</summary>
/// <param name="MoreCount">How many Rules the caller may read there are beyond the first <see cref="MAX_NAMED" />.</param>
public sealed record RulesInUse(IReadOnlyList<RuleInUse> Rules, int MoreCount, int HiddenCount)
{
    /// <summary>The most Rules one answer names.</summary>
    public const int MAX_NAMED = 100;

    /// <summary>Whether any Rule uses it.</summary>
    public bool HasAny => Rules.Count + MoreCount + HiddenCount > 0;

    /// <summary>What there is to tell of <paramref name="readable" /> and of <paramref name="hiddenCount" /> Rules the caller may not read.</summary>
    public static RulesInUse From(IReadOnlyList<RuleInUse> readable, int hiddenCount) => new(readable.Take(MAX_NAMED).ToList(), Math.Max(0, readable.Count - MAX_NAMED), hiddenCount);
}
