using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Finds the tasks the caller may read and checks whether they may change them.</summary>
internal interface ITaskAccess
{
    /// <summary>The task with <paramref name="taskId" /> and its project, tracked; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read it.</summary>
    Task<TaskItem> FindAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>As <see cref="FindAsync" />, then refuses with <see cref="Refusal.ProjectChangeNotAllowed" /> unless the caller works on the owning team's projects.</summary>
    Task<TaskItem> FindForChangeAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>As <see cref="FindAsync" />, but refuses a subtask, which lives in its parent's projects, with <see cref="Refusal.UnknownTask" />.</summary>
    Task<TaskItem> FindInProjectsAsync(long taskId, CancellationToken cancellationToken);
}
