using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectAccess(HasanaDbContext db, IVisibility visibility, IChangeActor actor, ISharedReads reads) : IProjectAccess
{
    public Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken) => HasAsync(TeamRight.WorkOnProjects, teamId, cancellationToken);

    public async Task<IReadOnlySet<long>> WorkedAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken) =>
        (await actor.RightsInEachAsync(teamIds, cancellationToken)).Where(team => team.Value.Has(TeamRight.WorkOnProjects)).Select(team => team.Key).ToHashSet();

    public async Task<IReadOnlySet<long>> DispatchedAmongAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken) =>
        (await actor.RightsInEachAsync(teamIds, cancellationToken)).Where(team => team.Value.Has(TeamRight.Dispatch)).Select(team => team.Key).ToHashSet();

    public Task<bool> CanLeadAsync(long teamId, CancellationToken cancellationToken) => HasAsync(TeamRight.Lead, teamId, cancellationToken);

    public Task<bool> CanDispatchAsync(long teamId, CancellationToken cancellationToken) => HasAsync(TeamRight.Dispatch, teamId, cancellationToken);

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
        Project project = await reads.OnceAsync(projectId, () => RequireReadAsync(projectId, cancellationToken));
        await RequireWorkAsync(project.TeamId, cancellationToken);
        return project;
    }

    private async Task<bool> HasAsync(TeamRight right, long teamId, CancellationToken cancellationToken) =>
        (await actor.RightsInAsync(teamId, cancellationToken)).Has(right);
}
