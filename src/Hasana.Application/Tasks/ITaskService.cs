using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITaskService
{
    /// <summary>A task as its pane shows it; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a To do task named in one step after the last task of the section and answers its id. Whoever works on the
    ///     owning team's projects may; anyone else is refused with <see cref="Refusal.ProjectChangeNotAllowed" />.
    /// </summary>
    Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken);

    /// <summary>Adds a subtask after the task's last one and answers its id, under the same rule as <see cref="QuickAddAsync" />.</summary>
    Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken);

    /// <summary>Renames a task and sets its description as Markdown, kept as written, under the same rule as <see cref="QuickAddAsync" />.</summary>
    Task EditTaskAsync(TaskEditForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The HTML a description written as <paramref name="markdown" /> would show, without saving it; refuses with
    ///     <see cref="Refusal.DescriptionTooLong" />.
    /// </summary>
    Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>Sets a task's status, under the same rule as <see cref="QuickAddAsync" />.</summary>
    Task SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Assigns a task to a person of its owning team, who is never a Guest. A lead or Dispatcher of the team or a team
    ///     above may, and a member too unless the team is lead-only; refuses with <see cref="Refusal.AssignmentNotAllowed" />,
    ///     <see cref="Refusal.GuestCannotBeAssigned" /> or <see cref="Refusal.AssigneeNotInTeam" />.
    /// </summary>
    Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken);

    /// <summary>The people <see cref="AssignTaskAsync" /> accepts for a task, by name; none when the caller may not assign it.</summary>
    Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Makes the caller a follower of a task they may read; following twice changes nothing.</summary>
    Task FollowTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Stops the caller following a task they may read; not following changes nothing.</summary>
    Task UnfollowTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Moves a subtask among its siblings, under the same rule as <see cref="QuickAddAsync" />.</summary>
    Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken);
}
