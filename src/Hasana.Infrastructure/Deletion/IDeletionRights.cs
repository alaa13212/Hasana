using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Deletion;

/// <summary>Who may delete a task, a project or a portfolio.</summary>
internal interface IDeletionRights
{
    /// <summary>
    ///     Whether the caller may delete <paramref name="task" />: its Requester, or whoever
    ///     created it when it has none, a lead or Dispatcher of the team that assigns it or of a team above, or a workspace admin.
    /// </summary>
    Task<bool> MayDeleteTaskAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Whether the caller may delete a project or portfolio that the team with <paramref name="teamId" /> owns: the lead of that team or of a team above, or a workspace admin.</summary>
    Task<bool> MayDeleteOwnedByAsync(long teamId, CancellationToken cancellationToken);
}
