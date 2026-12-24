using Hasana.Domain.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What the caller may do to a Selection as it stands: the actions some task refuses, and the tags of every project of the tasks that the caller may read, by name.</summary>
/// <param name="Blocked">The refused actions.</param> <param name="Tags">The tags.</param>
/// <param name="SubtaskCount">How many subtasks at any depth go when the tasks are deleted, without those selected; 0 when the caller may not delete them.</param>
public sealed record SelectionStanding(IReadOnlyList<BlockedAction> Blocked, IReadOnlyList<SelectionTag> Tags, int SubtaskCount)
{
    /// <summary>The tasks the caller may read, in the order they were named.</summary>
    public IReadOnlyList<SelectedTaskLink> Links { get; init; } = [];

    /// <summary>How many tasks that In progress would change wait on open tasks.</summary>
    public int WaitingToStartCount { get; init; }

    /// <summary>How many tasks that Done would change wait on open tasks.</summary>
    public int WaitingToCompleteCount { get; init; }

    /// <summary>The standing of the tasks that <paramref name="readout" /> was read of.</summary>
    public static SelectionStanding From(SelectionReadout readout)
    {
        IReadOnlyList<BlockedAction> blocked = BlockedAction.ListOf(readout.Blocking);
        bool canDelete = blocked.All(action => action.Action != SelectionAction.Delete);
        return new SelectionStanding(blocked, readout.Tags, canDelete ? readout.SubtaskCount : 0)
        {
            Links = readout.Links,
            WaitingToStartCount = readout.WaitingToStartCount,
            WaitingToCompleteCount = readout.WaitingToCompleteCount,
        };
    }

    /// <summary>The tasks that stop <paramref name="action" />; none when every task allows it.</summary>
    public IReadOnlyList<BlockingTask> BlockingOf(SelectionAction action) => Blocked.FirstOrDefault(blocked => blocked.Action == action)?.Tasks ?? [];

    /// <summary>How many tasks setting <paramref name="status" /> would start or complete while they wait on open tasks.</summary>
    public int WaitingCountOf(WorkStatus status) => status switch
    {
        WorkStatus.InProgress => WaitingToStartCount,
        WorkStatus.Done => WaitingToCompleteCount,
        _ => 0,
    };
}
