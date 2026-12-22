namespace Hasana.Server.Client.Timelines;

/// <summary>How closely a Timeline shows time.</summary>
public enum TimelineZoom
{
    /// <summary>Each day has its own number.</summary>
    Days,

    /// <summary>Each week has its first day's number.</summary>
    Weeks,

    /// <summary>Each month has its name.</summary>
    Months,
}
