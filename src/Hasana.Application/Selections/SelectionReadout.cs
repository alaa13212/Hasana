namespace Hasana.Application.Selections;

/// <summary>What is read of the tasks of a Selection for its <see cref="SelectionStanding" />.</summary>
/// <param name="Blocking">The tasks in the way of each action.</param> <param name="Tags">The tags, by name.</param> <param name="Links">The tasks the caller may read.</param>
public sealed record SelectionReadout(IReadOnlyDictionary<SelectionAction, IReadOnlyList<BlockingTask>> Blocking, IReadOnlyList<SelectionTag> Tags, IReadOnlyList<SelectedTaskLink> Links)
{
    /// <summary>How many subtasks are below the tasks at any depth, without those selected, also when the caller may not read them.</summary>
    public int SubtaskCount { get; init; }

    /// <summary>How many tasks are not started.</summary>
    public int NotStartedCount { get; init; }

    /// <summary>How many tasks are in progress.</summary>
    public int InProgressCount { get; init; }

    /// <summary>How many tasks are completed, those Approved included.</summary>
    public int CompletedCount { get; init; }

    /// <summary>How many tasks the caller follows.</summary>
    public int FollowedCount { get; init; }

    /// <summary>How many tasks not in progress wait on open tasks.</summary>
    public int WaitingToStartCount { get; init; }

    /// <summary>How many tasks not completed wait on open tasks.</summary>
    public int WaitingToCompleteCount { get; init; }

    /// <summary>How many tasks not completed miss Expected deliverables.</summary>
    public int MissingExpectedCount { get; init; }

    /// <summary>The Custom fields of the projects all the tasks share, in the order each project lists them.</summary>
    public IReadOnlyList<SelectionField> Fields { get; init; } = [];

    /// <summary>The projects that list some of the tasks.</summary>
    public IReadOnlyList<SelectionProject> Projects { get; init; } = [];
}
