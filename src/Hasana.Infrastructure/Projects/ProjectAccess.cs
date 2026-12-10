using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectAccess(ITeamRights rights, ICurrentSession session) : IProjectAccess
{
    public async Task<bool> CanWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        long personId = session.PersonId ?? throw new InvalidOperationException("Project requests need a signed-in person.");
        return (await rights.GetAsync(personId, teamId, cancellationToken)).Has(TeamRight.WorkOnProjects);
    }

    public async Task RequireWorkAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await CanWorkAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }
}
