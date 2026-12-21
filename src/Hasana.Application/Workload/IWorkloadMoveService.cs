using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Workload;

/// <summary>Rebalancing on a team's or a portfolio's Workload: moving a task in its view, or waiting in the Intake of a team a team's Workload shows, to other days, another person, or both.</summary>
[RemoteService]
public interface IWorkloadMoveService
{
    /// <summary>
    ///     Whether the caller may move the task's dates, and where each member of the Workload would take it on reassigning; refuses with
    ///     <see cref="Refusal.UnknownWorkloadScope" />, <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.UnknownPortfolio" />, <see cref="Refusal.WorkloadNotAllowed" />,
    ///     <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.OtherWorkNotMoved" />.
    /// </summary>
    [Authorize]
    Task<WorkloadMoveChoices> GetChoicesAsync(WorkloadTaskQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves the task's dates by the asked days and reassigns it as one change, holding the Due date notices for Undo; refuses as
    ///     <see cref="GetChoicesAsync" /> does, with <see cref="Refusal.WorkloadMoveTooFar" />, or as the date change or the assignment refuses.
    /// </summary>
    [Authorize]
    Task<WorkloadMoveResult> MoveAsync(WorkloadMoveForm form, CancellationToken cancellationToken);
}
