using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Projects;

internal sealed class SharedProjectLists(IServiceScopeFactory scopes) : ISharedProjectLists
{
    private readonly JoinedReads<ProjectListKey, ProjectListRows> _reads = new();

    public Task<ProjectListRows> ReadAsync(ProjectListKey key, Project project, CancellationToken cancellationToken) => _reads.ReadAsync(key, () => ReadForAllAsync(key, project), cancellationToken);

    private async Task<ProjectListRows> ReadForAllAsync(ProjectListKey key, Project project)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IQueryable<TaskHome> homes = scope.ServiceProvider.GetRequiredService<HasanaDbContext>().TaskHomes.AsNoTracking().Where(home => home.ProjectId == key.ProjectId);
        if (key.IsOpenOnly)
            homes = homes.Where(home => home.Task.ClosedAt == null);

        return await scope.ServiceProvider.GetRequiredService<IProjectListReader>()
            .ReadAsync(new ProjectListSource(project, homes, key.Order, key.Today) { ShouldReadProgress = key.ShouldReadProgress }, CancellationToken.None);
    }
}
