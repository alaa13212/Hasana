using Hasana.Domain.Positions;

namespace Hasana.Domain.Extensions;

public static class PositionedListExtensions
{
    /// <summary>Moves <paramref name="item" /> by <paramref name="places" /> in <paramref name="items" />, stopping at either end, and numbers the list; false when it stays where it was.</summary>
    public static bool Move<T>(this List<T> items, T item, int places) where T : class, IPositioned
    {
        int from = items.IndexOf(item);
        int to = (int)Math.Clamp((long)from + places, 0, items.Count - 1);
        items.RemoveAt(from);
        items.Insert(to, item);
        PositionedList.Number(items);
        return to != from;
    }
}
