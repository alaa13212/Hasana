using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Extensions;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectAccess(HasanaDbContext db, ITeamRights rights, IVisibility visibility, ICurrentSession session) : IProjectAccess
{
    public async Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        return (await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(TeamRight.WorkOnProjects);
    }

    public async Task RequireWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await CanWorkAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    public async Task<bool> CanWorkOnAnyAsync(CancellationToken cancellationToken) =>
        (await visibility.GetScopeAsync(cancellationToken)).CanWorkOnProjects;

    public async Task RequireWorkOnAnyAsync(CancellationToken cancellationToken)
    {
        if (!await CanWorkOnAnyAsync(cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    public async Task<Project> RequireReadAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Projects.AsNoTracking().Include(project => project.Team).Where(scope.Projects)
                   .SingleOrDefaultAsync(project => project.Id == projectId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownProject);
    }

    public async Task RequireWorkOnProjectAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await RequireReadAsync(projectId, cancellationToken);
        await RequireWorkAsync(project.TeamId, cancellationToken);
    }
}
