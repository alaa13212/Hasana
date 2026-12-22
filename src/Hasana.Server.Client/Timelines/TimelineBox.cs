namespace Hasana.Server.Client.Timelines;

/// <summary>Where a bar or diamond stands on a Timeline: its two ends, and how far down its row stands, in pixels.</summary>
public readonly record struct TimelineBox(TimelineEdges Ends, int Top)
{
    /// <summary>How far down the row's middle stands, in pixels.</summary>
    public int Middle => Top + TimelineRow.HEIGHT / 2;

    /// <summary>How far down the row ends, in pixels.</summary>
    public int Bottom => Top + TimelineRow.HEIGHT;
}
