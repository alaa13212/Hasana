namespace Hasana.Domain.Extensions;

/// <summary>Helpers for sequences and counts.</summary>
public static class EnumerableExtensions
{
    private const double MIDDLE = 0.5;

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

    /// <summary>The key with the highest count; null when two share it or there is none.</summary>
    public static TKey? KeyWithMost<TKey>(this IReadOnlyDictionary<TKey, int> counts) where TKey : struct
    {
        TKey[] leading = counts.Where(count => count.Value == counts.Values.Max()).Select(count => count.Key).ToArray();
        return leading.Length == 1 ? leading[0] : null;
    }

    /// <summary>The middle of the values, between the two middle ones when their number is even; null for none.</summary>
    public static double? Median(this IEnumerable<double> values) => values.Quantile(MIDDLE);

    /// <summary>The value the share <paramref name="share" /> of the values lie at or below, between the two nearest ones when it falls between them; null for none.</summary>
    public static double? Quantile(this IEnumerable<double> values, double share)
    {
        double[] ordered = values.Order().ToArray();
        if (ordered.Length == 0)
            return null;

        double place = (ordered.Length - 1) * share;
        double below = ordered[(int)Math.Floor(place)];
        double above = ordered[(int)Math.Ceiling(place)];
        return below + (above - below) * (place - Math.Floor(place));
    }
}
