using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What a change makes of the row of the task with <paramref name="TaskId" />.</summary>
public readonly record struct RowChange(long TaskId, Func<TaskRow, TaskRow> Make)
{
    /// <summary>The move of a task to the status <paramref name="request" /> asks for.</summary>
    public static RowChange From(StatusRequest request) => new(request.TaskId, row => row.MovedTo(request.Status));

    /// <summary><paramref name="row" /> with the change made, when it is of the task that changed.</summary>
    public TaskRow MadeTo(TaskRow row) => row.Id == TaskId ? Make(row) : row;
}
