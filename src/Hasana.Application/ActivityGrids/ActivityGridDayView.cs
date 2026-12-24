namespace Hasana.Application.ActivityGrids;

/// <summary>What was finished on one day of an Activity grid, newest first; private work is only a number, and <c>HasMore</c> tells of work left out of <c>Items</c>.</summary>
public sealed record ActivityGridDayView(IReadOnlyList<FinishedWorkView> Items, bool HasMore, int PrivateCount)
{
    /// <summary>The day with the <paramref name="items" /> of it listed and what <paramref name="counts" /> counted on it.</summary>
    public static ActivityGridDayView Of(IReadOnlyList<FinishedWorkView> items, IReadOnlyList<FinishedWorkCount> counts) =>
        new(items, items.Count < counts.Where(count => count.Kind is not null).Sum(count => count.Count), counts.Where(count => count.Kind is null).Sum(count => count.Count));
}
