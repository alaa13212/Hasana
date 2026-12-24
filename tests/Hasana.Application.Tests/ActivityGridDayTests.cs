using Hasana.Application.ActivityGrids;

namespace Hasana.Application.Tests;

public sealed class ActivityGridDayTests
{
    [Theory]
    [InlineData(new[] { 5, 1, 40, 2, 3, 9, 8, 4 }, new[] { 3, 1, 4, 1, 2, 4, 3, 2 })]
    [InlineData(new[] { 7 }, new[] { 1 })]
    [InlineData(new[] { 1, 1, 1, 1, 1, 6, 6, 90 }, new[] { 1, 1, 1, 1, 1, 3, 3, 4 })]
    [InlineData(new int[0], new int[0])]
    public void Active_days_split_evenly_among_the_shades_and_days_with_the_same_total_share_one(int[] totals, int[] shades)
    {
        DateOnly first = new(2026, 12, 1);

        IReadOnlyList<ActivityGridDay> days = ActivityGridDay.ListOf(totals.Select((total, place) => new FinishedWorkCount(first.AddDays(place), FinishedWorkKind.TaskClosed, total)));

        Assert.Equal(totals, days.Select(day => day.Total));
        Assert.Equal(shades, days.Select(day => day.Shade));
    }
}
