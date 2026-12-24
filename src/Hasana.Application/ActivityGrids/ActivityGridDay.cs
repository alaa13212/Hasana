namespace Hasana.Application.ActivityGrids;

/// <summary>A day of an Activity grid on which work was finished: its shade, from 1 for the quietest, and how much was finished, by kind.</summary>
public sealed record ActivityGridDay(DateOnly Day, int Shade, IReadOnlyList<FinishedWorkCount> Counts)
{
    /// <summary>How many shades the days with finished work are split among.</summary>
    public const int SHADES = 4;

    /// <summary>How much was finished in all, private work included.</summary>
    public int Total => Counts.Sum(count => count.Count);

    /// <summary>
    ///     The days <paramref name="counts" /> are of, by date, split evenly among the shades from the quietest to the busiest; days with the same total share a shade.
    /// </summary>
    public static IReadOnlyList<ActivityGridDay> ListOf(IEnumerable<FinishedWorkCount> counts)
    {
        List<ActivityGridDay> days = counts.GroupBy(count => count.Day).OrderBy(day => day.Key)
            .Select(day => new ActivityGridDay(day.Key, 1, day.OrderBy(count => count.Kind is null).ThenBy(count => count.Kind).ToList())).ToList();
        int[] totals = days.Select(day => day.Total).Order().ToArray();
        Dictionary<int, int> shades = totals.Distinct().ToDictionary(total => total, total => 1 + Array.IndexOf(totals, total) * SHADES / totals.Length);
        return days.Select(day => day with { Shade = shades[day.Total] }).ToList();
    }
}
