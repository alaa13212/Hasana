using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Activity;

[RemoteService]
public interface ITaskActivityService
{
    /// <summary>A task's activity history, newest first; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read the task.</summary>
    Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken);
}
