namespace Hasana.Server.Client.Timelines;

/// <summary>Where a bar starts and ends, in pixels from the chart's left edge; a diamond starts and ends on its middle.</summary>
public readonly record struct TimelineEdges(int Left, int Right)
{
    /// <summary>How long the bar is; 0 for a diamond.</summary>
    public int Width => Right - Left;
}
