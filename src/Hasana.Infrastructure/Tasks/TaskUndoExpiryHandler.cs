using Hasana.Application.Jobs;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Sends any notices a task change still holds when its Undo token expires and forgets the change.</summary>
internal sealed class TaskUndoExpiryHandler(ITaskUndoCoordinator coordinator) : IJobHandler<TaskUndoExpiry>
{
    public Task HandleAsync(TaskUndoExpiry job, CancellationToken cancellationToken) =>
        coordinator.ExpireAsync(job.Token, cancellationToken);
}
