using Hasana.Domain.Tasks;

namespace Hasana.Application.Selections;

/// <summary>What the caller may do to a Selection as it stands: the actions some task refuses, and the tags of every project of the tasks that the caller may read, by name.</summary>
/// <param name="Blocked">The refused actions.</param> <param name="Tags">The tags.</param>
/// <param name="SubtaskCount">How many subtasks at any depth go when the tasks are deleted, without those selected; 0 when the caller may not delete them.</param>
public sealed record SelectionStanding(IReadOnlyList<BlockedAction> Blocked, IReadOnlyList<SelectionTag> Tags, int SubtaskCount)
{
    /// <summary>The tasks the caller may read, in the order they were named.</summary>
    public IReadOnlyList<SelectedTaskLink> Links { get; init; } = [];

    /// <summary>How many tasks the caller may read are not started.</summary>
    public int NotStartedCount { get; init; }

    /// <summary>How many tasks the caller may read are in progress.</summary>
    public int InProgressCount { get; init; }

    /// <summary>How many tasks the caller may read are completed, those Approved included.</summary>
    public int CompletedCount { get; init; }

    /// <summary>How many tasks the caller follows.</summary>
    public int FollowedCount { get; init; }

    /// <summary>How many tasks that In progress would change wait on open tasks.</summary>
    public int WaitingToStartCount { get; init; }

    /// <summary>How many tasks that Done would change wait on open tasks.</summary>
    public int WaitingToCompleteCount { get; init; }

    /// <summary>How many tasks that Done would change miss Expected deliverables.</summary>
    public int MissingExpectedCount { get; init; }

    /// <summary>The Custom fields of the projects that all the tasks share and the caller may read, in the order each project lists them.</summary>
    public IReadOnlyList<SelectionField> Fields { get; init; } = [];

    /// <summary>The projects that list some of the tasks and that the caller may read.</summary>
    public IReadOnlyList<SelectionProject> Projects { get; init; } = [];

    /// <summary>The standing of the tasks that <paramref name="readout" /> was read of.</summary>
    public static SelectionStanding From(SelectionReadout readout)
    {
        IReadOnlyList<BlockedAction> blocked = BlockedAction.ListOf(readout.Blocking);
        bool canDelete = blocked.All(action => action.Action != SelectionAction.Delete);
        return new SelectionStanding(blocked, readout.Tags, canDelete ? readout.SubtaskCount : 0)
        {
            Links = readout.Links,
            NotStartedCount = readout.NotStartedCount,
            InProgressCount = readout.InProgressCount,
            CompletedCount = readout.CompletedCount,
            FollowedCount = readout.FollowedCount,
            WaitingToStartCount = readout.WaitingToStartCount,
            WaitingToCompleteCount = readout.WaitingToCompleteCount,
            MissingExpectedCount = readout.MissingExpectedCount,
            Fields = readout.Fields,
            Projects = readout.Projects,
        };
    }

    /// <summary>The tasks that stop <paramref name="action" />; none when every task allows it.</summary>
    public IReadOnlyList<BlockingTask> BlockingOf(SelectionAction action) => Blocked.FirstOrDefault(blocked => blocked.Action == action)?.Tasks ?? [];

    /// <summary>Whether some task allows <paramref name="action" />.</summary>
    public bool IsAllowedBySome(SelectionAction action) => BlockingOf(action).Count < Links.Count;

    /// <summary>How many tasks setting <paramref name="status" /> would start or complete while they wait on open tasks.</summary>
    public int WaitingCountOf(WorkStatus status) => status switch
    {
        WorkStatus.InProgress => WaitingToStartCount,
        WorkStatus.Done => WaitingToCompleteCount,
        _ => 0,
    };

    /// <summary>How many tasks setting <paramref name="status" /> would complete while they miss Expected deliverables.</summary>
    public int MissingCountOf(WorkStatus status) => status == WorkStatus.Done ? MissingExpectedCount : 0;
}
