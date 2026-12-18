namespace Hasana.Application.MyWork;

/// <summary>A person's My Tasks: what is their move, in the order they keep it, what waits on others and what they completed this week.</summary>
public sealed record MyTasks(IReadOnlyList<MyTaskRow> YourMove, IReadOnlyList<MyTaskRow> WaitingOnOthers, IReadOnlyList<MyTaskRow> CompletedThisWeek);
