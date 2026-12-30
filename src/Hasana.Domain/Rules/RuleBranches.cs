namespace Hasana.Domain.Rules;

/// <summary>The Branches of a <see cref="Rule" /> by their <see cref="RuleBranch.Position" />, the same as others when they hold the same ones.</summary>
public sealed record RuleBranches(IReadOnlyList<RuleBranch> All)
{
    /// <summary>The most Branches one set holds, Otherwise counted.</summary>
    public const int MAX_IN_SET = 10;

    /// <summary>How many levels Branches go within one another.</summary>
    public const int MAX_LEVELS = 3;

    /// <summary>The most Branches one Rule holds, with every set of the <see cref="MAX_LEVELS" /> full.</summary>
    public const int MAX_IN_RULE = MAX_IN_SET + MAX_IN_SET * MAX_IN_SET + MAX_IN_SET * MAX_IN_SET * MAX_IN_SET;

    public bool Equals(RuleBranches? other) => other is not null && All.SequenceEqual(other.All);

    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (RuleBranch branch in All)
            hash.Add(branch);

        return hash.ToHashCode();
    }

    /// <summary>The <paramref name="branches" />; null for none.</summary>
    public static RuleBranches? Of(IReadOnlyList<RuleBranch> branches) => branches.Count == 0 ? null : new RuleBranches(branches);
}
