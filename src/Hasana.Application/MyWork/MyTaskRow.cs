using Hasana.Application.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>
///     A task as My Tasks lists it, with the project whose page shows it, null when no readable one does, whether the caller is its
///     assignee, and whether it came back to them. Two are equal when they hold the same task with equal lists.
/// </summary>
public sealed record MyTaskRow(TaskRow Task, long? ProjectId, bool IsAssigned, bool IsBack = false) : ITaskRowHolder
{
    /// <summary>The reviews, decisions and Wizard round answers the caller owes on the task, and the stalled ones they have to ask somebody else for, by kind, the soonest first; empty for none.</summary>
    public IReadOnlyList<OwedOfKind> Owed { get; init; } = [];

    /// <summary>The name of the project with <see cref="ProjectId" />; null for none.</summary>
    public string? ProjectName { get; init; }

    /// <summary>Whether the caller may change the task, and so complete it.</summary>
    public bool CanChange { get; init; } = IsAssigned;

    /// <summary>Whom and what the task waits on while it waits on others; empty for none.</summary>
    public IReadOnlyList<WaitedOn> WaitsOn { get; init; } = [];

    /// <summary>The row of <paramref name="task" /> with what <paramref name="readout" /> read of it for its reader's My Tasks.</summary>
    public static MyTaskRow From(TaskRow task, MyTaskReadout readout) =>
        new(task, readout.ProjectId, task.Assignee?.Id == readout.PersonId, readout.IsBack) { CanChange = readout.CanChange, Owed = readout.Owed, ProjectName = readout.ProjectName, WaitsOn = readout.WaitsOn };

    /// <summary>The row with <paramref name="task" /> as its task now stands.</summary>
    public MyTaskRow With(TaskRow task) => this with { Task = task };

    /// <summary>The row of <paramref name="copy" />, a copy of its task, on which nothing is owed yet and which waits on nobody.</summary>
    public MyTaskRow CopiedAs(TaskRow copy) => this with { Task = copy, IsBack = false, Owed = [], WaitsOn = [] };

    /// <summary>The row of a task on which the caller owes nothing more of <paramref name="kinds" />.</summary>
    public MyTaskRow Settling(IReadOnlyList<OwedKind> kinds) => kinds.Count == 0 ? this : this with { Owed = Owed.Where(owed => !kinds.Contains(owed.Kind)).ToList() };

    public bool Equals(MyTaskRow? other) => other is not null && Task == other.Task && (ProjectId, ProjectName, IsAssigned, IsBack, CanChange) == (other.ProjectId, other.ProjectName, other.IsAssigned, other.IsBack, other.CanChange)
                                            && Owed.SequenceEqual(other.Owed) && WaitsOn.SequenceEqual(other.WaitsOn);

    public override int GetHashCode() => HashCode.Combine(Task.Id, ProjectId, IsAssigned, IsBack, Owed.Count, WaitsOn.Count);
}
