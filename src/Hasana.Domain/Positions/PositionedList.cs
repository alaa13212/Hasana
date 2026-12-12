namespace Hasana.Domain.Positions;

/// <summary>The places of an ordered list.</summary>
public static class PositionedList
{
    /// <summary>Gives <paramref name="items" /> the places 1, 2, 3 and on, in the order given.</summary>
    public static void Number(IEnumerable<IPositioned> items)
    {
        int position = 0;
        foreach (IPositioned item in items)
            item.Position = ++position;
    }
}
