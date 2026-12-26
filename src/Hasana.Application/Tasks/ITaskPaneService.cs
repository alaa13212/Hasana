using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITaskPaneService
{
    /// <summary>Everything an opened task shows, each part as its own service answers it; refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<TaskPaneReading> GetPaneAsync(TaskPaneQuery query, CancellationToken cancellationToken);
}
