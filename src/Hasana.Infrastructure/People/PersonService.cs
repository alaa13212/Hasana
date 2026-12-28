using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonService(HasanaDbContext db, ICurrentPerson currentPerson, IAccessRequestSettling accessRequests, TimeProvider clock) : IPersonService
{
    public async Task<IReadOnlyList<ListedPerson>> ListAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        List<Person> people = await db.People.AsNoTracking().OrderBy(person => person.Name).ThenBy(person => person.Id).ToListAsync(cancellationToken);
        List<TeamMembership> roles = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Team)
            .Where(membership => membership.Team.RetiredAt == null)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .ToListAsync(cancellationToken);
        return ListedPerson.ListOf(people, roles.ToLookup(membership => membership.PersonId));
    }

    public async Task DeactivateAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        if (admin.Id == personId)
            throw new RefusedException(Refusal.CannotDeactivateYourself);

        await db.ChangeWhileNobodyConnectsAsync(() => DeactivateAsync(admin.Id, personId, cancellationToken));
    }

    /// <summary>Deactivates the person with <paramref name="personId" /> for the admin with <paramref name="adminId" />, ends their agents' connections and closes their open Access requests.</summary>
    private async Task DeactivateAsync(long adminId, long personId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        await db.HoldProjectsOwnedByAsync([personId], cancellationToken);
        await db.HoldPeopleForAsync(adminId, [personId], cancellationToken);
        Person person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == personId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownPerson);
        person.DeactivatedAt ??= now;
        List<AgentConnection> standing = await db.AgentConnections.Where(connection => connection.PersonId == personId && connection.EndedAt == null).ToListAsync(cancellationToken);
        foreach (AgentConnection connection in standing)
            connection.End(now);

        await db.PushDevices.Where(device => device.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.SlackLinks.Where(link => link.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await accessRequests.SettleAllOfAsync(personId, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
    }
}
