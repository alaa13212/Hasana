using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Activity;

[RemoteService]
public interface ITaskActivityService
{
    /// <summary>A task's activity history, newest first, without the entries about subtasks the caller may not read when they read the task only by following below it; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read the task.</summary>
    Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     The latest changes and comments a person's agents made to tasks the caller may read, newest first, with the entries <see cref="GetActivityAsync" /> leaves out left out here too. Only workspace
    ///     admins ask for another person's (<see cref="Refusal.NotWorkspaceAdmin" />).
    /// </summary>
    Task<IReadOnlyList<AgentActionView>> GetByAgentsAsync(AgentActivityQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     What a description change of a task added and removed, with every Mention and inline attachment shown as its current name or, when
    ///     the caller may not read it or it no longer exists, as a private item; refuses with <see cref="Refusal.UnknownTask" /> unless the
    ///     caller may read the task, and with <see cref="Refusal.UnknownDescriptionChange" /> when the task no longer has that change.
    /// </summary>
    Task<DescriptionDiff> GetDescriptionChangesAsync(long taskId, long revisionId, CancellationToken cancellationToken);
}
