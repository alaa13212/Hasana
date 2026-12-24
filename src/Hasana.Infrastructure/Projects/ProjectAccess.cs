using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectAccess(HasanaDbContext db, IVisibility visibility, IChangeActor actor) : IProjectAccess
{
    public async Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        return (await actor.RightsInAsync(teamId, cancellationToken)).Has(TeamRight.WorkOnProjects);
    }

    public async Task<bool> CanLeadAsync(long teamId, CancellationToken cancellationToken) =>
        (await actor.RightsInAsync(teamId, cancellationToken)).Has(TeamRight.Lead);

    public async Task RequireWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await CanWorkAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    public async Task<Project> RequireReadAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.AsNoTracking().Include(project => project.Team).Where(scope.Projects)
                   .SingleOrDefaultAsync(project => project.Id == projectId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownProject);
    }

    public async Task<Project> RequireWorkOnProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await RequireReadAsync(projectId, cancellationToken);
        await RequireWorkAsync(project.TeamId, cancellationToken);
        return project;
    }
}
