using Hasana.Application.LiveUpdates;
using Hasana.Application.Visibility;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.LiveUpdates;

internal sealed class WatchRights(HasanaDbContext db, IVisibility visibility, ITaskAccess tasks, IProjectAccess projects) : IWatchRights
{
    public Task RequireTaskAsync(long taskId, CancellationToken cancellationToken) => tasks.RequireReadAsync(taskId, cancellationToken);

    public Task RequireProjectAsync(long projectId, CancellationToken cancellationToken) => projects.RequireReadAsync(projectId, cancellationToken);

    public async Task<IReadOnlySet<LiveItem>> WatchableAmongAsync(IReadOnlyCollection<LiveItem> items, CancellationToken cancellationToken)
    {
        long[] taskIds = items.Where(item => item.Kind == LiveItemKind.Task).Select(item => item.Id).Distinct().ToArray();
        long[] projectIds = items.Where(item => item.IsOfProject()).Select(item => item.Id).Distinct().ToArray();
        long[] portfolioIds = items.Where(item => item.Kind == LiveItemKind.Portfolio).Select(item => item.Id).Distinct().ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        HashSet<long> readableTasks = taskIds.Length == 0
            ? []
            : await db.Tasks.Where(scope.Tasks).Where(task => taskIds.Contains(task.Id) && task.Project != null!).Select(task => task.Id).ToHashSetAsync(cancellationToken);
        HashSet<long> readableProjects = projectIds.Length == 0
            ? []
            : await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToHashSetAsync(cancellationToken);
        HashSet<long> readablePortfolios = portfolioIds.Length == 0
            ? []
            : await db.Portfolios.Where(scope.Portfolios).Where(portfolio => portfolioIds.Contains(portfolio.Id)).Select(portfolio => portfolio.Id).ToHashSetAsync(cancellationToken);
        return items.Where(item => item.Kind switch
        {
            LiveItemKind.Task => readableTasks.Contains(item.Id),
            LiveItemKind.Portfolio => readablePortfolios.Contains(item.Id),
            _ => item.IsOfProject() && readableProjects.Contains(item.Id),
        }).ToHashSet();
    }
}
