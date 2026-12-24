using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>What My Tasks reads of one group: its tasks by who must act, each in order, those completed in the last 7 days, and the folds the person left otherwise than they start.</summary>
public sealed record MyTaskGroupReadout(IReadOnlyList<MyTaskRow> YourMove, IReadOnlyList<MyTaskRow> WaitingOnOthers, IReadOnlyList<MyTaskRow> CompletedThisWeek, IReadOnlyList<MyTaskFoldKind> Turned);
