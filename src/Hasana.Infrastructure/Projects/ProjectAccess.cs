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
    public Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken) => HasAsync(TeamRight.WorkOnProjects, teamId, cancellationToken);

    public Task<bool> CanLeadAsync(long teamId, CancellationToken cancellationToken) => HasAsync(TeamRight.Lead, teamId, cancellationToken);

    public Task<bool> CanDispatchAsync(long teamId, CancellationToken cancellationToken) => HasAsync(TeamRight.Dispatch, teamId, cancellationToken);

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

    private async Task<bool> HasAsync(TeamRight right, long teamId, CancellationToken cancellationToken) =>
        (await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(right);
}
