using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Finds the tasks the caller may read and checks whether they may change them.</summary>
internal interface ITaskAccess
{
    /// <summary>The task with <paramref name="taskId" /> and its project, tracked; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read it.</summary>
    Task<TaskItem> RequireReadAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, then refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless <see cref="CanChangeAsync" />.</summary>
    Task<TaskItem> FindForChangeAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change <paramref name="task" />: they work on the owning team's projects, are its assignee, or lead or dispatch its assignee team.</summary>
    Task<bool> CanChangeAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>As <see cref="RequireReadAsync" />, but refuses a subtask with <see cref="Refusal.UnknownTask" />.</summary>
    Task<TaskItem> FindInProjectsAsync(long taskId, CancellationToken cancellationToken);
}
