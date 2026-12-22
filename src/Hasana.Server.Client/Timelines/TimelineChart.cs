namespace Hasana.Server.Client.Timelines;

/// <summary>What a Timeline's chart draws on: its rows from the top and its days from the left.</summary>
public readonly record struct TimelineChart(IReadOnlyList<TimelineRow> Rows, TimelineScale Scale);
