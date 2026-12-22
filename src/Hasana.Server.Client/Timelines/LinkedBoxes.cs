namespace Hasana.Server.Client.Timelines;

/// <summary>Where the bars of a dependency's two tasks stand on a Timeline.</summary>
public readonly record struct LinkedBoxes(TimelineBox Blocking, TimelineBox Blocked);
