using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>What a change makes of the row of the task with <paramref name="TaskId" />.</summary>
public readonly record struct RowChange(long TaskId, Func<TaskRow, TaskRow> Make)
{
    /// <summary>The kinds of answer the person owes on the task no more; none unless the change gave them.</summary>
    public IReadOnlyList<OwedKind> Settled { get; private init; } = [];

    /// <summary>Whether the task leaves the list.</summary>
    public bool IsRemoval { get; private init; }

    /// <summary>Whether the change closes the task.</summary>
    public bool IsClosing { get; private init; }

    /// <summary>Whether the change reaches no other task, whose changes then need not wait for it.</summary>
    public bool IsAlone { get; private init; }

    /// <summary>The row of the task's copy, which goes right after it; null for a change that makes none.</summary>
    public TaskRow? Copy { get; private init; }

    /// <summary>The task with <paramref name="taskId" /> leaving the list.</summary>
    public static RowChange RemovalOf(long taskId) => new(taskId, row => row) { IsRemoval = true };

    /// <summary>The making of <paramref name="copy" />, the row of a copy of the task with <paramref name="taskId" />.</summary>
    public static RowChange CopyOf(long taskId, TaskRow copy) => new(taskId, row => row) { Copy = copy };

    /// <summary>The move of a task to the status <paramref name="request" /> asks for.</summary>
    public static RowChange From(StatusRequest request) => new(request.TaskId, row => row.MovedTo(request.Status)) { IsAlone = true, IsClosing = request.Status.IsClosed() };

    /// <summary>What undoing <paramref name="change" /> of a row makes of it where it was read since; null when the row before is not known.</summary>
    public static RowChange? UndoingOf(SentRowChange change)
    {
        if (change.Before is not { } before)
            return null;

        TaskRow after = change.Row.MadeTo(before);
        return new RowChange(change.Row.TaskId, row => row.Following(after, before));
    }

    /// <summary>What <paramref name="made" />, a change of the open task, makes of its row.</summary>
    public static RowChange From(MadeChange<TaskDetail> made) => new(made.After.Id, row => row.Following(made.Before, made.After))
    {
        IsRemoval = made.After.IsBeingDeleted,
        IsClosing = made.After.Status.IsClosed() && !made.Before.Status.IsClosed(),
        Settled =
        [
            .. made.Before.IsVerdictOffered() && !made.After.IsVerdictOffered() ? [OwedKind.Review] : Array.Empty<OwedKind>(),
            .. made.Before.IsAnswerOffered() && !made.After.IsAnswerOffered() ? [OwedKind.Decision] : Array.Empty<OwedKind>(),
            .. made.Before.IsLeftToLeads() && !made.After.IsLeftToLeads() ? [OwedKind.StalledAsk] : Array.Empty<OwedKind>(),
        ],
    };

    /// <summary>The <paramref name="rows" /> of one section with the change made.</summary>
    public IReadOnlyList<TaskRow> MadeTo(IReadOnlyList<TaskRow> rows)
    {
        RowChange change = this;
        return change switch
        {
            { IsRemoval: true } => rows.Where(row => row.Id != change.TaskId).ToList(),
            { Copy: { } copy } => rows.SelectMany(row => row.Id == change.TaskId ? new[] { row, copy } : [row]).ToList(),
            _ => rows.Select(change.MadeTo).ToList(),
        };
    }

    /// <summary><paramref name="row" /> with the change made, when it is of the task that changed.</summary>
    public TaskRow MadeTo(TaskRow row) => row.Id == TaskId ? Make(row) : row;
}
