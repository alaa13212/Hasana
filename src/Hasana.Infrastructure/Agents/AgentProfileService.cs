using Hasana.Application.Agents;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentProfileService(HasanaDbContext db, ICurrentSession session) : IAgentProfileService
{
    public async Task<AgentProfile> GetAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        Person person = await db.People.AsNoTracking().SingleAsync(candidate => candidate.Id == personId, cancellationToken);
        string organisation = await db.Organisations.Select(candidate => candidate.Name).SingleAsync(cancellationToken);
        List<AgentProfileTeam> teams = await db.TeamMemberships.Where(membership => membership.PersonId == personId)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .Select(membership => new AgentProfileTeam(membership.TeamId, membership.Team.Name, membership.Role))
            .ToListAsync(cancellationToken);
        return new AgentProfile(person.Id, person.Name, person.Email, organisation, person.IsWorkspaceAdmin, teams);
    }
}
