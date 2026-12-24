namespace Hasana.Application.ActivityGrids;

/// <summary>An Activity grid: the first and last day it shows, the days on which work was finished, and the earlier years that have any, latest first.</summary>
public sealed record ActivityGridView(DateOnly From, DateOnly To, IReadOnlyList<ActivityGridDay> Days, IReadOnlyList<int> Years)
{
    /// <summary>The grid over <paramref name="dates" /> of what <paramref name="readout" /> holds.</summary>
    public static ActivityGridView Of(ActivityGridDates dates, ActivityGridReadout readout) => new(dates.From, dates.To, ActivityGridDay.ListOf(readout.Counts), readout.Years);
}

/// <summary>What is read for an Activity grid: what each of its days counts, and the earlier years on which work was finished, latest first.</summary>
public readonly record struct ActivityGridReadout(IReadOnlyList<FinishedWorkCount> Counts, IReadOnlyList<int> Years);
