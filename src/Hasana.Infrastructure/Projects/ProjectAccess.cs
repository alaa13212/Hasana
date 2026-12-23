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

    public async Task<IReadOnlySet<long>> WorkedAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken) =>
        (await rights.GetEachAsync(session.RequirePersonId(), teamIds, cancellationToken)).Where(team => team.Value.Has(TeamRight.WorkOnProjects)).Select(team => team.Key).ToHashSet();

    public async Task<bool> CanLeadAsync(long teamId, CancellationToken cancellationToken) =>
        (await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(TeamRight.Lead);

    public async Task RequireWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await CanWorkAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    public async Task RequireCreateAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        await RequireWorkAsync(teamId, cancellationToken);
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
