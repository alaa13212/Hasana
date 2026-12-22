namespace Hasana.Server.Client.Browser;

/// <summary>What runs on each step of a drag of a Timeline's bar and for each line drawn from one bar to another.</summary>
public sealed record TimelineGestures(Func<TimelineDrag, Task> OnDragged, Func<DrawnLine, Task> OnDrawn);
