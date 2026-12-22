namespace Hasana.Server.Client.Timelines;

/// <summary>What a row of a Timeline shows.</summary>
public enum TimelineRowKind
{
    /// <summary>The name of a section, or of the group of tasks outside the project.</summary>
    Band,

    /// <summary>A dated task.</summary>
    Task,
}
