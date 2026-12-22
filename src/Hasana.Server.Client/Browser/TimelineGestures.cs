namespace Hasana.Server.Client.Browser;

/// <summary>What runs on each step of a drag on a Timeline, of a bar, of one of the project's dates or of a task with no date, and for each line drawn from one bar to another.</summary>
public sealed record TimelineGestures(Func<TimelineDrag, Task> OnDragged, Func<TimelineFlagDrag, Task> OnFlagDragged, Func<TimelineScheduling, Task> OnScheduled, Func<DrawnLine, Task> OnDrawn);
