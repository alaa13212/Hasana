using Hasana.Application.Filtering;

namespace Hasana.Application.Rules;

/// <summary>The Rules and Forms that use something about to be removed: the Rules of projects the caller may read and of Intakes, in the order of what they belong to and their places, and how many the caller may not read.</summary>
/// <param name="MoreCount">How many Rules the caller may read there are beyond the first <see cref="MAX_NAMED" />.</param>
public sealed record RulesAndFormsInUse(IReadOnlyList<RuleInUse> Rules, int MoreCount, int HiddenCount)
{
    /// <summary>The most Rules one answer names.</summary>
    public const int MAX_NAMED = 100;

    /// <summary>The Forms of the project a section, Custom field or Tag is removed from that use it, in the order they were made; empty for any other thing.</summary>
    public IReadOnlyList<FilterChoice> Forms { get; init; } = [];

    /// <summary>Whether any Rule uses it.</summary>
    public bool HasRules => Rules.Count + MoreCount + HiddenCount > 0;

    /// <summary>Whether any Rule or Form uses it.</summary>
    public bool HasAny => HasRules || Forms.Count > 0;

    /// <summary>What there is to tell of <paramref name="readout" />.</summary>
    public static RulesAndFormsInUse From(RulesAndFormsInUseReadout readout) => new(readout.Named, Math.Max(0, readout.ReadableCount - readout.Named.Count), readout.HiddenCount) { Forms = readout.Forms };
}

/// <summary>What was read of the users of a thing: the first <see cref="RulesAndFormsInUse.MAX_NAMED" /> of the Rules the caller may read, how many they may and may not read, and the Forms.</summary>
public readonly record struct RulesAndFormsInUseReadout(IReadOnlyList<RuleInUse> Named, int ReadableCount, int HiddenCount, IReadOnlyList<FilterChoice> Forms);
