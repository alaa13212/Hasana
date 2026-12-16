namespace Hasana.Domain.Extensions;

/// <summary>Helpers for sequences.</summary>
public static class EnumerableExtensions
{
    /// <summary>The items in order, less each one whose key is that of the item kept just before it.</summary>
    public static List<T> WithoutRepeats<T, TKey>(this IEnumerable<T> items, Func<T, TKey> keyOf)
    {
        List<T> kept = new();
        foreach (T item in items)
        {
            if (kept.Count == 0 || !EqualityComparer<TKey>.Default.Equals(keyOf(kept[^1]), keyOf(item)))
                kept.Add(item);
        }

        return kept;
    }
}
