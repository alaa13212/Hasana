namespace Hasana.Application.Selections;

/// <summary>What the caller may do to a Selection as it stands: the actions some task refuses, and the tags of every project of the tasks that the caller may read, by name.</summary>
/// <param name="Blocked">The refused actions.</param> <param name="Tags">The tags.</param> <param name="SubtaskCount">How many subtasks at any depth go when the tasks are deleted, without those selected.</param>
public sealed record SelectionStanding(IReadOnlyList<BlockedAction> Blocked, IReadOnlyList<SelectionTag> Tags, int SubtaskCount)
{
    /// <summary>The tasks the caller may read, in the order they were named.</summary>
    public IReadOnlyList<SelectedTaskLink> Links { get; init; } = [];

    /// <summary>The tasks that stop <paramref name="action" />; none when every task allows it.</summary>
    public IReadOnlyList<BlockingTask> BlockingOf(SelectionAction action) => Blocked.FirstOrDefault(blocked => blocked.Action == action)?.Tasks ?? [];
}
