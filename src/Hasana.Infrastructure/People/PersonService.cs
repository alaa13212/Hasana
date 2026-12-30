using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.AuthenticatorCodes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

internal sealed class PersonService(
    HasanaDbContext db,
    ICurrentPerson currentPerson,
    IAccessRequestSettling accessRequests,
    IPersonAccess access,
    IAuthenticatorCodeChecks codeChecks,
    IChangeList changes,
    IJobQueue jobs,
    TimeProvider clock) : IPersonService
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

        await db.ChangeWhileNobodyConnectsAsync(() => DeactivateAsync(admin, personId, cancellationToken));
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
            changes.Add(admin, OrganisationSettingChange.OfPerson(OrganisationSetting.PersonStanding,
                new RecordedPersonChange(person.Name, RecordedPersonState.Deactivated, RecordedPersonState.Active)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            await jobs.EnqueueAsync(new RecheckReviews(personId), cancellationToken);
        });
    }

    public async Task MakeWorkspaceAdminAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeTogetherAsync(async () =>
        {
            await RequireRoleKeptHereAsync(cancellationToken);
            await db.HoldPeopleForAsync(admin.Id, [personId], cancellationToken);
            Person person = await FindAsync(personId, cancellationToken);
            if (person.IsDeactivated)
                throw new RefusedException(Refusal.PersonDeactivated);
            if (!person.HasJoined)
                throw new RefusedException(Refusal.PersonNotJoined);
            if (person.IsWorkspaceAdmin)
                return;

            person.IsWorkspaceAdmin = true;
            changes.Add(admin, OrganisationSettingChange.OfPerson(OrganisationSetting.WorkspaceAdmin,
                new RecordedPersonChange(person.Name, RecordedPersonState.NotWorkspaceAdmin, RecordedPersonState.WorkspaceAdmin)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
    }

    public async Task RemoveWorkspaceAdminAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeTogetherAsync(async () =>
        {
            await RequireRoleKeptHereAsync(cancellationToken);
            await db.HoldWorkspaceAdminsAndAsync(personId, cancellationToken);
            Person person = await FindAsync(personId, cancellationToken);
            if (!person.IsWorkspaceAdmin)
                return;
            if (!await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(other => other.Id != personId, cancellationToken))
                throw new RefusedException(Refusal.LastWorkspaceAdmin);

            await RequireAdminWithPasswordBesideAsync(personId, cancellationToken);

            person.IsWorkspaceAdmin = false;
            changes.Add(admin, OrganisationSettingChange.OfPerson(OrganisationSetting.WorkspaceAdmin,
                new RecordedPersonChange(person.Name, RecordedPersonState.WorkspaceAdmin, RecordedPersonState.NotWorkspaceAdmin)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
    }

    public async Task RemoveAuthenticatorCodeAsync(long personId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        if (admin.Id == personId)
            throw new RefusedException(Refusal.CannotRemoveOwnAuthenticatorCode);

        await db.ChangeWhileNobodyConnectsAsync(async () =>
        {
            await db.HoldPeopleForAsync(admin.Id, [personId], cancellationToken);
            Person person = await FindAsync(personId, cancellationToken);
            if (!person.HasAuthenticatorCode)
                throw new RefusedException(Refusal.AuthenticatorCodeNotSet);

            await access.EndElsewhereAsync(personId, cancellationToken);
            await codeChecks.RemoveAsync(personId, cancellationToken);
            changes.Add(admin, OrganisationSettingChange.OfPerson(OrganisationSetting.AuthenticatorCode,
                new RecordedPersonChange(person.Name, RecordedPersonState.AuthenticatorCodeSet, RecordedPersonState.AuthenticatorCodeRemoved)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
    }

    /// <summary>Keeps the Team source as it is until the open transaction ends, and refuses with <see cref="Refusal.WorkspaceAdminsFollowProvider" /> while it is the provider's groups.</summary>
    private async Task RequireRoleKeptHereAsync(CancellationToken cancellationToken)
    {
        await db.HoldTeamSourceAsync(cancellationToken);
        if (await db.ReadTeamSourceAsync(cancellationToken) == TeamSource.ProviderGroups)
            throw new RefusedException(Refusal.WorkspaceAdminsFollowProvider);
    }

    /// <summary>Refuses with <see cref="Refusal.LastAdminWithPassword" /> while no sign-in provider is connected and no active workspace admin other than <paramref name="personId" /> has a password. Hold the workspace admins first.</summary>
    private async Task RequireAdminWithPasswordBesideAsync(long personId, CancellationToken cancellationToken)
    {
        if (await db.SignInProviders.AnyAsync(cancellationToken))
            return;
        if (!await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(other => other.Id != personId && other.PasswordHash != null, cancellationToken))
            throw new RefusedException(Refusal.LastAdminWithPassword);
    }

    /// <summary>The person with <paramref name="personId" />; refuses with <see cref="Refusal.UnknownPerson" /> when there is none.</summary>
    private async Task<Person> FindAsync(long personId, CancellationToken cancellationToken) =>
        await db.People.SingleOrDefaultAsync(candidate => candidate.Id == personId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownPerson);

    /// <summary>Deactivates the person with <paramref name="personId" /> for <paramref name="admin" />, ends their agents' connections, closes their open Access requests and removes their invite and their unused links to reset a password or sign in as an admin.</summary>
    private async Task DeactivateAsync(Person admin, long personId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        await db.HoldProjectsOwnedByAsync([personId], cancellationToken);
        await db.HoldPersonBesideAdminsAsync(personId, cancellationToken);
        Person person = await FindAsync(personId, cancellationToken);
        bool isAdminLeaving = person is { IsWorkspaceAdmin: true, IsDeactivated: false };
        if (!person.IsDeactivated)
        {
            person.DeactivatedAt = now;
            changes.Add(admin, OrganisationSettingChange.OfPerson(OrganisationSetting.PersonStanding,
                new RecordedPersonChange(person.Name, RecordedPersonState.Active, RecordedPersonState.Deactivated)));
        }

        List<AgentConnection> standing = await db.AgentConnections.Where(connection => connection.PersonId == personId && connection.EndedAt == null).ToListAsync(cancellationToken);
        foreach (AgentConnection connection in standing)
            connection.End(now);

        await db.PushDevices.Where(device => device.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.Invites.Where(invite => invite.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.PasswordResets.Where(reset => reset.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.AdminSignInLinks.Where(link => link.PersonId == personId && link.UsedAt == null).ExecuteDeleteAsync(cancellationToken);
        await db.SlackLinks.Where(link => link.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await db.SlackTies.Where(tie => tie.PersonId == personId).ExecuteDeleteAsync(cancellationToken);
        await accessRequests.SettleAllOfAsync(personId, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        if (isAdminLeaving)
            await RequireAdminWithPasswordBesideAsync(personId, cancellationToken);

        await jobs.EnqueueAsync(new RecheckReviews(personId), cancellationToken);
    }
}
