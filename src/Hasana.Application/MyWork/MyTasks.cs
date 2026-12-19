namespace Hasana.Application.MyWork;

/// <summary>
///     A person's My Tasks: what is their move, in the order they keep it, split into the tasks outside their own sections and those
///     sections in order; what waits on others; and what they completed this week.
/// </summary>
public sealed record MyTasks(
    IReadOnlyList<MyTaskRow> YourMove,
    IReadOnlyList<MyTaskRow> WaitingOnOthers,
    IReadOnlyList<MyTaskRow> CompletedThisWeek,
    IReadOnlyList<MyTaskSectionView>? Sections = null);
