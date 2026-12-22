namespace Hasana.Server.Client.Timelines;

/// <summary>A run of whole days on a Timeline, in pixels from the chart's left edge.</summary>
/// <param name="First">The first day of the run.</param>
/// <param name="IsToday">Whether today is one of the days.</param>
public sealed record TimelineSpan(DateOnly First, int X, int Width, bool IsToday);
