using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>What a change makes of the row of the task with <paramref name="TaskId" />.</summary>
public readonly record struct RowChange(long TaskId, Func<TaskRow, TaskRow> Make)
{
    /// <summary>The kinds of answer the person owes on the task no more; none unless the change gave them.</summary>
    public IReadOnlyList<OwedKind> Settled { get; private init; } = [];

    /// <summary>Whether the task leaves the list.</summary>
    public bool IsRemoval { get; private init; }

    /// <summary>The task with <paramref name="taskId" /> leaving the list.</summary>
    public static RowChange RemovalOf(long taskId) => new(taskId, row => row) { IsRemoval = true };

    /// <summary>The move of a task to the status <paramref name="request" /> asks for.</summary>
    public static RowChange From(StatusRequest request) => new(request.TaskId, row => row.MovedTo(request.Status));

    /// <summary>What <paramref name="made" />, a change of the open task, makes of its row.</summary>
    public static RowChange From(MadeChange<TaskDetail> made) => new(made.After.Id, row => row.Following(made.Before, made.After))
    {
        IsRemoval = made.After.IsBeingDeleted,
        Settled =
        [
            .. made.Before.IsReviewAwaited() && !made.After.IsReviewAwaited() ? [OwedKind.Review] : Array.Empty<OwedKind>(),
            .. made.Before.IsDecisionAwaited() && !made.After.IsDecisionAwaited() ? [OwedKind.Decision] : Array.Empty<OwedKind>(),
        ],
    };

    /// <summary><paramref name="row" /> with the change made, when it is of the task that changed.</summary>
    public TaskRow MadeTo(TaskRow row) => row.Id == TaskId ? Make(row) : row;
}
