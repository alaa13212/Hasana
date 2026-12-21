using Hasana.Application.Workload;

namespace Hasana.Server.Client.Rebalancing;

/// <summary>A move someone makes on a Workload, with the name of the task it moves.</summary>
public sealed record WorkloadMove(WorkloadMoveForm Form, string TaskName)
{
    /// <summary>The move of <paramref name="task" /> on <paramref name="workload" /> that keeps its dates and assignee, until <see cref="By" /> or <see cref="To" /> changes them.</summary>
    public static WorkloadMove Of(TeamWorkload workload, WorkloadTask task) =>
        new(new WorkloadMoveForm { TeamId = workload.TeamId, TaskId = task.TaskId!.Value }, task.Name!);

    /// <summary>This move, also moving the task's dates by <paramref name="days" />.</summary>
    public WorkloadMove By(int days) => new(new WorkloadMoveForm { TeamId = Form.TeamId, TaskId = Form.TaskId, Days = days, Seat = Form.Seat }, TaskName);

    /// <summary>This move, also assigning the task to <paramref name="seat" />, or keeping its assignee when null.</summary>
    public WorkloadMove To(WorkloadSeat? seat) => new(new WorkloadMoveForm { TeamId = Form.TeamId, TaskId = Form.TaskId, Days = Form.Days, Seat = seat }, TaskName);
}
