using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectAccess(ITeamRights rights, ICurrentSession session) : IProjectAccess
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
}
