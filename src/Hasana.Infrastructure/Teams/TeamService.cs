using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamService(HasanaDbContext db, ILiveReach reach, ICurrentSession session, TimeProvider clock) : ITeamService
{
    private long CallerId => session.RequirePersonId();

    public async Task<TeamList> GetTeamsAsync(CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(CallerId, cancellationToken);
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        ILookup<long, TeamMembership> memberships = (await db.TeamMemberships.AsNoTracking().Include(membership => membership.Person).ToListAsync(cancellationToken))
            .ToLookup(membership => membership.TeamId);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        return new TeamList(
            standing.IsWorkspaceAdmin,
            teams.Select(team => new TeamSummary(team.Id, team.Name, team.ParentId, tree.RightsIn(team.Id, standing), memberships[team.Id].Count(), LeadsAmong(memberships[team.Id]))).ToList(),
            await db.ReadTeamSourceAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<TeamMember>> GetMembersAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        List<TeamMember> members = await db.TeamMemberships
            .Where(membership => membership.TeamId == teamId)
            .Select(membership => new TeamMember(membership.PersonId, membership.Person.Name, membership.Role))
            .ToListAsync(cancellationToken);
        return members.OrderBy(member => member.Role).ThenBy(member => member.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<IReadOnlyList<PersonSummary>> GetPeopleAsync(CancellationToken cancellationToken)
    {
        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null)
            .OrderBy(person => person.Name)
            .ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }

    public async Task<long> CreateTeamAsync(NewTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(CallerId, cancellationToken);
        if (form.ParentId is { } parentId && !tree.Contains(parentId))
            throw new RefusedException(Refusal.UnknownTeam);

        bool isAllowed = form.ParentId is { } parent
            ? tree.RightsIn(parent, standing).Has(TeamRight.CreateSubTeam)
            : standing.IsWorkspaceAdmin;
        if (!isAllowed)
            throw new RefusedException(Refusal.TeamCreationNotAllowed);

        Team team = new() { Name = form.Name.Trim(), ParentId = form.ParentId, CreatedAt = clock.GetUtcNow() };
        db.Teams.Add(team);
        await db.SaveChangesAsync(cancellationToken);
        return team.Id;
    }

    public async Task MoveTeamAsync(MoveTeamForm form, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("LOCK TABLE teams IN EXCLUSIVE MODE", cancellationToken);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(form.TeamId) || (form.ParentId is { } parentId && !tree.Contains(parentId)))
            throw new RefusedException(Refusal.UnknownTeam);
        if (!tree.RightsIn(form.TeamId, await db.ReadStandingAsync(CallerId, cancellationToken)).Has(TeamRight.Move))
            throw new RefusedException(Refusal.TeamMoveNotAllowed);
        if (form.ParentId is { } parent && tree.IsSameOrBelow(parent, form.TeamId))
            throw new RefusedException(Refusal.TeamBelowItself);

        await db.Teams.Where(team => team.Id == form.TeamId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(team => team.ParentId, form.ParentId), cancellationToken);
        IReadOnlyList<LiveItem> affected = await reach.ReachOfTeamAsync(db, form.TeamId, cancellationToken);
        reach.Record(db, affected);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SetMemberAsync(MembershipForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await RefuseUnlessManagerAsync(form.TeamId, cancellationToken);
        await RefuseWhileProviderManagesAsync(cancellationToken);
        long personId = form.PersonId!.Value;
        if (!await db.People.AnyAsync(person => person.Id == personId, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        string role = form.Role.ToString();
        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO team_memberships (team_id, person_id, role) VALUES ({form.TeamId}, {personId}, {role})
             ON CONFLICT (team_id, person_id) DO UPDATE SET role = excluded.role
             """,
            cancellationToken);
        IReadOnlyList<LiveItem> affected = await reach.ReachOfTeamAsync(db, form.TeamId, cancellationToken);
        reach.Record(db, affected);
    }

    public async Task RemoveMemberAsync(long teamId, long personId, CancellationToken cancellationToken)
    {
        await RefuseUnlessManagerAsync(teamId, cancellationToken);
        await RefuseWhileProviderManagesAsync(cancellationToken);
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            db.TeamMemberships.RemoveRange(await db.TeamMemberships
                .Where(membership => membership.TeamId == teamId && membership.PersonId == personId)
                .ToListAsync(cancellationToken));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    private static IReadOnlyList<PersonSummary> LeadsAmong(IEnumerable<TeamMembership> memberships) =>
        memberships.Where(membership => membership.Role == TeamRole.Lead).Select(membership => PersonSummary.From(membership.Person))
            .OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Refuses with <see cref="Refusal.MembershipsFollowProvider" /> while the Team source is the provider's groups.</summary>
    private async Task RefuseWhileProviderManagesAsync(CancellationToken cancellationToken)
    {
        if (await db.ReadTeamSourceAsync(cancellationToken) == TeamSource.ProviderGroups)
            throw new RefusedException(Refusal.MembershipsFollowProvider);
    }

    /// <summary>Refuses unless the caller may manage the members of <paramref name="teamId" />.</summary>
    private async Task RefuseUnlessManagerAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);
        if (!tree.RightsIn(teamId, await db.ReadStandingAsync(CallerId, cancellationToken)).Has(TeamRight.ManageMembers))
            throw new RefusedException(Refusal.MembershipChangeNotAllowed);
    }
}
