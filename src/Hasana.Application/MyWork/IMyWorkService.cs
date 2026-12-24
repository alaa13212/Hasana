using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.MyWork;

[RemoteService]
public interface IMyWorkService
{
    /// <summary>
    ///     The caller's My Tasks: the tasks assigned to them and those whose review or decision they owe, grouped into Recently assigned
    ///     and their own sections, with the ones assigned to them and completed in the last 7 days. <paramref name="query" /> narrows every group.
    /// </summary>
    Task<MyTasks> GetMyTasksAsync(MyTasksQuery query, CancellationToken cancellationToken);

    /// <summary>The first of the caller's open tasks that wait on others in their My Tasks, the longest waiting first.</summary>
    Task<WaitingTasks> GetWaitingTasksAsync(WaitingTasksQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves a task that is the caller's move to another place in its group, into one of their own sections or into Recently assigned.
    ///     Refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.UnknownSection" />.
    /// </summary>
    Task MoveAsync(MoveMyTaskForm form, CancellationToken cancellationToken);

    /// <summary>Adds a section to the end of the caller's own My Tasks and returns its id. Refuses with <see cref="Refusal.MissingSectionName" />.</summary>
    Task<long> AddSectionAsync(NewMyTaskSectionForm form, CancellationToken cancellationToken);

    /// <summary>Renames one of the caller's own sections. Refuses with <see cref="Refusal.UnknownSection" /> or <see cref="Refusal.MissingSectionName" />.</summary>
    Task RenameSectionAsync(RenameMyTaskSectionForm form, CancellationToken cancellationToken);

    /// <summary>Removes one of the caller's own sections; its tasks go to Recently assigned. Refuses with <see cref="Refusal.UnknownSection" />.</summary>
    Task RemoveSectionAsync(long sectionId, CancellationToken cancellationToken);

    /// <summary>Opens or closes a fold of the caller's own My Tasks, which stays so on every device of theirs. Refuses with <see cref="Refusal.UnknownSection" />.</summary>
    Task SetFoldAsync(FoldMyTasksForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     What the caller should see to today: their tasks late or due today, the reviews and decisions they owe on each task where one is due
    ///     today or overdue, and the Intake items past target of the teams they lead or dispatch for.
    /// </summary>
    Task<TodayView> GetTodayAsync(CancellationToken cancellationToken);
}
