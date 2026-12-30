using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonService(HasanaDbContext db, ICurrentPerson currentPerson, IAccessRequestSettling accessRequests, IJobQueue jobs, TimeProvider clock) : IPersonService
{
    public async Task<IReadOnlyList<ListedPerson>> ListAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        List<Person> people = await db.People.AsNoTracking().OrderBy(person => person.Name).ThenBy(person => person.Id).ToListAsync(cancellationToken);
        List<TeamMembership> roles = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Team)
            .Where(membership => membership.Team.RetiredAt == null)
            .OrderBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .ToListAsync(cancellationToken);
        Dictionary<long, int> openTaskCounts = await db.Tasks.Where(task => task.ClosedAt == null && task.AssigneeId != null).GroupBy(task => task.AssigneeId!.Value)
            .Select(tasks => new { PersonId = tasks.Key, Count = tasks.Count() }).ToDictionaryAsync(tasks => tasks.PersonId, tasks => tasks.Count, cancellationToken);
        return ListedPerson.ListOf(people, new ListedWork(roles.ToLookup(membership => membership.PersonId), openTaskCounts));
    }

    public async Task DeactivateAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        if (admin.Id == personId)
            throw new RefusedException(Refusal.CannotDeactivateYourself);

        await db.ChangeWhileNobodyConnectsAsync(() => DeactivateAsync(admin.Id, personId, cancellationToken));
    }

    public async Task ReactivateAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeTogetherAsync(async () =>
        {
            await db.HoldPeopleForAsync(admin.Id, [personId], cancellationToken);
            Person person = await FindAsync(personId, cancellationToken);
            if (!person.IsDeactivated)
                return;

            person.DeactivatedAt = null;
            person.SessionVersion++;
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            await jobs.EnqueueAsync(new RecheckReviews(personId), cancellationToken);
        });
    }

    /// <summary>The person with <paramref name="personId" />; refuses with <see cref="Refusal.UnknownPerson" /> when there is none.</summary>
    private async Task<Person> FindAsync(long personId, CancellationToken cancellationToken) =>
        await db.People.SingleOrDefaultAsync(candidate => candidate.Id == personId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownPerson);

    /// <summary>Deactivates the person with <paramref name="personId" /> for the admin with <paramref name="adminId" />, ends their agents' connections, closes their open Access requests and removes their invite and their unused links to reset a password or sign in as an admin.</summary>
    private async Task DeactivateAsync(long adminId, long personId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        await db.HoldProjectsOwnedByAsync([personId], cancellationToken);
        await db.HoldPeopleForAsync(adminId, [personId], cancellationToken);
        Person person = await FindAsync(personId, cancellationToken);
        person.DeactivatedAt ??= now;
        List<AgentConnection> standing = await db.AgentConnections.Where(connection => connection.PersonId == personId && connection.EndedAt == null).ToListAsync(cancellationToken);
        foreach (AgentConnection connection in standing)
            connection.End(now);

        await db.PushDevices.Where(device => device.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.Invites.Where(invite => invite.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.PasswordResets.Where(reset => reset.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.AdminSignInLinks.Where(link => link.PersonId == personId && link.UsedAt == null).ExecuteDeleteAsync(cancellationToken);
        await db.SlackLinks.Where(link => link.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await accessRequests.SettleAllOfAsync(personId, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        await jobs.EnqueueAsync(new RecheckReviews(personId), cancellationToken);
    }
}
