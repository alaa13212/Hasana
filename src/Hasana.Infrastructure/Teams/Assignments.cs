using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class Assignments(HasanaDbContext db, ITeamRights rights, ICurrentSession session) : IAssignments
{
    public async Task RequireAsync(long teamId, long assigneeId, CancellationToken cancellationToken)
    {
        long callerId = session.PersonId ?? throw new InvalidOperationException("Assignment needs a signed-in person.");
        if (!await db.People.AnyAsync(person => person.Id == assigneeId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        TeamRole? assigneeRole = await db.TeamMemberships
            .Where(membership => membership.TeamId == teamId && membership.PersonId == assigneeId)
            .Select(membership => (TeamRole?)membership.Role)
            .SingleOrDefaultAsync(cancellationToken);
        bool isLeadOnly = await db.Teams.Where(team => team.Id == teamId).Select(team => team.IsLeadOnly).SingleAsync(cancellationToken);
        AssignmentAttempt attempt = new(await rights.GetAsync(callerId, teamId, cancellationToken), isLeadOnly, assigneeRole);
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
}
