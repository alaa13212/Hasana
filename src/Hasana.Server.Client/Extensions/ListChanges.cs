namespace Hasana.Server.Client.Extensions;

/// <summary>A list as it stands once a change of the person's is made, before the server says so.</summary>
public static class ListChanges
{
    /// <summary>The list without the items <paramref name="isGone" /> holds for.</summary>
    public static IReadOnlyList<T> Without<T>(this IReadOnlyList<T> items, Predicate<T> isGone) => items.Where(item => !isGone(item)).ToList();

    /// <summary>The list with what <paramref name="change" /> makes of the items <paramref name="isChanged" /> holds for.</summary>
    public static IReadOnlyList<T> Changing<T>(this IReadOnlyList<T> items, Predicate<T> isChanged, Func<T, T> change) => items.Select(item => isChanged(item) ? change(item) : item).ToList();

    /// <summary>The list with the first item <paramref name="isMoved" /> holds for moved by <paramref name="places" />, as far as the list goes.</summary>
    public static IReadOnlyList<T> Moving<T>(this IReadOnlyList<T> items, Predicate<T> isMoved, int places)
    {
        List<T> ordered = items.ToList();
        int from = ordered.FindIndex(isMoved);
        if (from < 0)
            return items;

        T moved = ordered[from];
        ordered.RemoveAt(from);
        ordered.Insert(Math.Clamp(from + places, 0, ordered.Count), moved);
        return ordered;
    }
}
