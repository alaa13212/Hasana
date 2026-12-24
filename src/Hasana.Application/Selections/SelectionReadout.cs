namespace Hasana.Application.Selections;

/// <summary>What is read of the tasks of a Selection for its <see cref="SelectionStanding" />.</summary>
/// <param name="Blocking">The tasks in the way of each action.</param> <param name="Tags">The tags, by name.</param> <param name="Links">The tasks the caller may read.</param>
public sealed record SelectionReadout(IReadOnlyDictionary<SelectionAction, IReadOnlyList<BlockingTask>> Blocking, IReadOnlyList<SelectionTag> Tags, IReadOnlyList<SelectedTaskLink> Links)
{
    /// <summary>How many subtasks are below the tasks at any depth, without those selected, also when the caller may not read them.</summary>
    public int SubtaskCount { get; init; }

    /// <summary>How many tasks not in progress wait on open tasks.</summary>
    public int WaitingToStartCount { get; init; }

    /// <summary>How many tasks not completed wait on open tasks.</summary>
    public int WaitingToCompleteCount { get; init; }
}
