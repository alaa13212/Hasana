namespace Hasana.Domain.Rules;

/// <summary>The Branches a task took in a <see cref="RuleRun" />, as the Rule had them then; the same as another when it holds the same ones.</summary>
/// <param name="Taken">The Branches, each within the one before it.</param>
/// <param name="DidMatchNone">Whether there was a further set of Branches of which none matched.</param>
public sealed record RuleRoute(IReadOnlyList<RuleRouteStep> Taken, bool DidMatchNone)
{
    public bool Equals(RuleRoute? other) => other is not null && DidMatchNone == other.DidMatchNone && Taken.SequenceEqual(other.Taken);

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(DidMatchNone);
        foreach (RuleRouteStep step in Taken)
            hash.Add(step);

        return hash.ToHashCode();
    }
}
