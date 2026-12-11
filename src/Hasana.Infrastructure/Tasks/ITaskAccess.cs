using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Whether the caller may read a task.</summary>
internal interface ITaskAccess
{
    /// <summary>The task with <paramref name="taskId" /> and its project; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read it.</summary>
    Task<TaskItem> RequireReadAsync(long taskId, CancellationToken cancellationToken);
}
