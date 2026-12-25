namespace Hasana.Domain.Rules;

/// <summary>The people, or the Template roles, an action of a <see cref="Rule" /> names, the same as another when it holds the same ids in the same order.</summary>
public sealed record RulePeople(IReadOnlyList<long> Ids)
{
    public bool Equals(RulePeople? other) => other is not null && Ids.SequenceEqual(other.Ids);

    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (long id in Ids)
            hash.Add(id);

        return hash.ToHashCode();
    }

    /// <summary>Those with <paramref name="ids" />, each once; null for none.</summary>
    public static RulePeople? Of(IEnumerable<long> ids) => ids.Distinct().ToArray() is { Length: > 0 } named ? new RulePeople(named) : null;
}
