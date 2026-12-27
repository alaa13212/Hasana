using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>What the tasks a project shows wait on, as its Timeline draws it and its Calendar view flags it.</summary>
public sealed record ProjectDependencies
{
    /// <summary>No dependencies.</summary>
    public static ProjectDependencies None { get; } = new();

    /// <summary>The dependencies of the dated tasks shown on dated tasks the caller may read, and those of <see cref="OutsideTasks" /> on either.</summary>
    public IReadOnlyList<DependencyLine> Lines { get; init; } = [];

    /// <summary>The dated tasks in no list of the project that block a dated one shown and that the caller may read, the earliest first; only open ones when the project shows only those.</summary>
    public IReadOnlyList<TaskRow> OutsideTasks { get; init; } = [];

    /// <summary>By the id of each of <see cref="OutsideTasks" />, the name of the project whose page shows it to the caller; a task of no project they may read is left out.</summary>
    public IReadOnlyDictionary<long, string> OutsideProjectNames { get; init; } = new Dictionary<long, string>();

    /// <summary>The ids of the open tasks shown that wait on an open task the caller may not read.</summary>
    public IReadOnlyList<long> TaskIdsWaitingOnPrivate { get; init; } = [];

    /// <summary>The ids of the dated tasks shown and of <see cref="OutsideTasks" /> that the caller may change.</summary>
    public IReadOnlySet<long> ChangeableTaskIds { get; init; } = new HashSet<long>();

    /// <summary>Whether the caller may link the two tasks, retype their dependency and remove it: they may change either.</summary>
    public bool CanLink(long taskId, long otherTaskId) => ChangeableTaskIds.Contains(taskId) || ChangeableTaskIds.Contains(otherTaskId);

    /// <summary>The ids of the open tasks whose dates break a dependency on an open task they wait on that the caller may read, found anew at each call.</summary>
    public IReadOnlySet<long> FindTaskIdsInConflict() => Lines.Where(line => line.IsInConflict).Select(line => line.BlockedTaskId).ToHashSet();

    /// <summary>The dependencies <paramref name="readout" /> holds, its outside tasks the earliest first.</summary>
    public static ProjectDependencies From(ProjectDependenciesReadout readout) => new()
    {
        Lines = readout.Lines,
        OutsideTasks = readout.OutsideTasks.OrderBy(row => row.StartDate ?? row.DueDate).ThenBy(row => row.Id).ToList(),
        OutsideProjectNames = readout.OutsideProjectNames,
        TaskIdsWaitingOnPrivate = readout.TaskIdsWaitingOnPrivate,
        ChangeableTaskIds = readout.ChangeableTaskIds,
    };

    /// <summary>The dependencies with <paramref name="line" /> in place of the one between the same tasks the same way, if any.</summary>
    public ProjectDependencies With(DependencyLine line) => this with { Lines = [.. Without(line).Lines, line] };

    /// <summary>The dependencies without the one between the tasks of <paramref name="line" /> the same way.</summary>
    public ProjectDependencies Without(DependencyLine line) =>
        this with { Lines = Lines.Where(other => (other.BlockingTaskId, other.BlockedTaskId) != (line.BlockingTaskId, line.BlockedTaskId)).ToList() };
}

/// <summary>What is read for the dependencies of the tasks a project shows, its outside tasks in any order.</summary>
public readonly record struct ProjectDependenciesReadout(
    IReadOnlyList<DependencyLine> Lines,
    IReadOnlyList<TaskRow> OutsideTasks,
    IReadOnlyDictionary<long, string> OutsideProjectNames,
    IReadOnlyList<long> TaskIdsWaitingOnPrivate,
    IReadOnlySet<long> ChangeableTaskIds);
