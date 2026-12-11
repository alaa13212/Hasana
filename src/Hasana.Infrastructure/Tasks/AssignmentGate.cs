using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class AssignmentGate(HasanaDbContext db, ITeamRights rights, ICurrentSession session) : IAssignmentGate
{
    public async Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken) =>
        AssignmentRule.MayAssign(await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken), await IsLeadOnlyAsync(teamId, cancellationToken));

    public async Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = new(await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken), await IsLeadOnlyAsync(teamId, cancellationToken), null);
        if (!AssignmentRule.MayAssign(attempt.Assigner, attempt.IsLeadOnly))
            return [];

        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Person)
            .Where(membership => membership.TeamId == teamId && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return memberships
            .Where(membership => AssignmentRule.Check(attempt with { AssigneeRole = membership.Role }) is null)
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .Select(membership => PersonSummary.From(membership.Person))
            .ToList();
    }

    public async Task RequireAsync(long teamId, long assigneeId, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == assigneeId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        TeamRole? assigneeRole = await db.TeamMemberships
            .Where(membership => membership.TeamId == teamId && membership.PersonId == assigneeId)
            .Select(membership => (TeamRole?)membership.Role)
            .SingleOrDefaultAsync(cancellationToken);
        AssignmentAttempt attempt = new(await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken), await IsLeadOnlyAsync(teamId, cancellationToken), assigneeRole);
        Refusal? refusal = AssignmentRule.Check(attempt) switch
        {
            AssignmentDenial.AssignerNotAllowed => Refusal.AssignmentNotAllowed,
            AssignmentDenial.AssigneeIsGuest => Refusal.GuestCannotBeAssigned,
            AssignmentDenial.AssigneeNotInTeam => Refusal.AssigneeNotInTeam,
            _ => null,
        };
        if (refusal is { } reason)
            throw new RefusedException(reason);
    }

    private async Task<bool> IsLeadOnlyAsync(long teamId, CancellationToken cancellationToken) =>
        await db.Teams.Where(team => team.Id == teamId).Select(team => team.IsLeadOnly).SingleAsync(cancellationToken);
}
