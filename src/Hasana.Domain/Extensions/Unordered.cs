namespace Hasana.Domain.Extensions;

/// <summary>A list whose order does not matter: the same as another that holds the same items.</summary>
public readonly record struct Unordered<T>(IReadOnlyList<T> Items)
{
    public bool Equals(Unordered<T> other) => Items.ToHashSet().SetEquals(other.Items);

    public override int GetHashCode() => Items.Distinct().Aggregate(0, (sum, item) => sum ^ (item?.GetHashCode() ?? 0));
}
