using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.MyWork;

[RemoteService]
public interface IMyWorkService
{
    /// <summary>
    ///     The caller's My Tasks: the tasks assigned to them and those whose review or decision they owe, grouped by who must act,
    ///     with the ones assigned to them and completed in the last 7 days. <paramref name="query" /> narrows every group.
    /// </summary>
    Task<MyTasks> GetMyTasksAsync(MyTasksQuery query, CancellationToken cancellationToken);

    /// <summary>Moves a task of the caller's Your move to another place in it. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task MoveAsync(MoveMyTaskForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     What the caller should see to today: their tasks late or due today, the reviews and decisions they owe that are due today or
    ///     overdue, and the Intake items past target of the teams they lead or dispatch for.
    /// </summary>
    Task<TodayView> GetTodayAsync(CancellationToken cancellationToken);
}
