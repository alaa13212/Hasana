using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Deletion;

[RemoteService]
public interface IDeletionService
{
    /// <summary>
    ///     Deletes a task with its subtasks at any depth, from every project, and tells nobody: for its Requester, or whoever created it
    ///     when it has no Requester, a lead or Dispatcher of its Assignee team (else of its owning project's team) or of a team above, and workspace
    ///     admins. Refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.TaskDeleteNotAllowed" />.
    /// </summary>
    Task DeleteTaskAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a project with the tasks that live only in it, handing a task that another project lists to the next project that lists it:
    ///     for the lead of its owning team or of a team above, and workspace admins. Refuses with <see cref="Refusal.UnknownProject" /> or
    ///     <see cref="Refusal.ProjectDeleteNotAllowed" />.
    /// </summary>
    Task DeleteProjectAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>Everything deleted that has a row of its own, newest first; workspace admins only (<see cref="Refusal.NotWorkspaceAdmin" />).</summary>
    Task<IReadOnlyList<DeletedItem>> GetDeletedAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Brings a deleted item back as it was, with what went with it, apart from a goal's connection that would now close a circle and its owner if they may no longer own it; workspace admins only. Refuses with <see cref="Refusal.UnknownDeletedItem" />
    ///     and, while the comment, task or project it belongs to is deleted, <see cref="Refusal.DeletedWithin" />.
    /// </summary>
    Task RestoreAsync(DeletedItemForm form, CancellationToken cancellationToken);

    /// <summary>Removes a deleted item for good, with what went with it; workspace admins only. Refuses with <see cref="Refusal.UnknownDeletedItem" />.</summary>
    Task PurgeAsync(DeletedItemForm form, CancellationToken cancellationToken);
}
