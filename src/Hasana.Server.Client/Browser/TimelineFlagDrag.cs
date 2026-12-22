namespace Hasana.Server.Client.Browser;

/// <summary>A drag of one of a project's dates on its Timeline as the browser reports it, with the pointer's place.</summary>
/// <param name="Days">How many days later the pointer is than where the drag began; negative for earlier.</param>
public readonly record struct TimelineFlagDrag(TimelineFlag Flag, TimelineDragStage Stage, int Days, TimelinePoint Point);
