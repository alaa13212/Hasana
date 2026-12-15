using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Deletion;

/// <summary>Who may delete a task or a project.</summary>
internal interface IDeletionRights
{
    /// <summary>
    ///     Whether the caller may delete <paramref name="task" />, which needs its <see cref="TaskItem.Project" /> loaded: its Requester, or whoever
    ///     created it when it has none, a lead or Dispatcher of the team that assigns it or of a team above, or a workspace admin.
    /// </summary>
    Task<bool> MayDeleteTaskAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Whether the caller may delete <paramref name="project" />: the lead of its owning team or of a team above, or a workspace admin.</summary>
    Task<bool> MayDeleteProjectAsync(Project project, CancellationToken cancellationToken);

    /// <summary>Whether the caller is a workspace admin.</summary>
    Task<bool> IsAdminAsync(CancellationToken cancellationToken);
}
