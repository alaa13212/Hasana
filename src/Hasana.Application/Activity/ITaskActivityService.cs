using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Activity;

[RemoteService]
public interface ITaskActivityService
{
    /// <summary>The newest entries of a task's Activity history for each part of its feed, as <see cref="GetActivityAsync" /> reads them.</summary>
    Task<LatestTaskActivity<ActivityView>> GetLatestActivityAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     A page of a task's Activity history, newest first, without the entries that name what the caller may not read, such as a project or a Custom field, or, when they read the task only by
    ///     following below it, a subtask; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read the task.
    /// </summary>
    Task<ActivityPage<ActivityView>> GetActivityAsync(TaskActivityQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     A page of the changes, comments, verdicts and answers to Decision requests a person's agents made on tasks the caller may read and of the changes they made to projects the caller may read, newest first, with the entries <see cref="GetActivityAsync" /> leaves out left out here too. Only workspace
    ///     admins ask for another person's (<see cref="Refusal.NotWorkspaceAdmin" />).
    /// </summary>
    Task<ActivityPage<AgentActionView>> GetByAgentsAsync(AgentActivityQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     What a description change of a task added and removed, with every Mention and inline attachment shown as its current name or, when
    ///     the caller may not read it or it no longer exists, as a private item; refuses with <see cref="Refusal.UnknownTask" /> unless the
    ///     caller may read the task, and with <see cref="Refusal.UnknownDescriptionChange" /> when the task no longer has that change.
    /// </summary>
    Task<DescriptionDiff> GetDescriptionChangesAsync(long taskId, long revisionId, CancellationToken cancellationToken);
}
