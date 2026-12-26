using Hasana.Application.LiveUpdates;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.LiveUpdates;

internal sealed class WatchRights(ITaskAccess tasks, IProjectAccess projects) : IWatchRights
{
    public Task RequireTaskAsync(long taskId, CancellationToken cancellationToken) => tasks.RequireReadAsync(taskId, cancellationToken);

    public Task RequireProjectAsync(long projectId, CancellationToken cancellationToken) => projects.RequireReadAsync(projectId, cancellationToken);
}
