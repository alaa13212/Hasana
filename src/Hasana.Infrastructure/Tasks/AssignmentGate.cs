using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class AssignmentGate(HasanaDbContext db, ITeamRights rights, ICurrentSession session) : IAssignmentGate
{
    public async Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        return AssignmentRule.MayAssign(attempt.Assigner, attempt.IsLeadOnly);
    }

    public async Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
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

    public async Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await MayAssignAsync(teamId, cancellationToken))
            return [];

        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Person)
            .Where(membership => membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .OrderBy(membership => membership.Person.Name).ThenBy(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        ILookup<long, PersonSummary> people = memberships.ToLookup(membership => membership.TeamId, membership => PersonSummary.From(membership.Person));
        return teams.Select(team => new TeamChoice(team.Id, team.Name, people[team.Id].ToList())).ToList();
    }

    public async Task<AssignmentPlacement> PlaceAsync(long teamId, AssignTaskForm form, CancellationToken cancellationToken)
    {
        if (!await MayAssignAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.AssignmentNotAllowed);

        if (form.PersonId is { } personId)
            return await PlacePersonAsync(new Wanted(teamId, personId, form.TeamId), cancellationToken);

        if (form.TeamId is not { } destination)
            throw new RefusedException(Refusal.UnknownPerson);

        if (!await db.Teams.AnyAsync(team => team.Id == destination, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        return new AssignmentPlacement(destination);
    }

    private async Task<AssignmentPlacement> PlacePersonAsync(Wanted wanted, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == wanted.PersonId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        List<TeamMembership> seats = await db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.PersonId == wanted.PersonId && (wanted.NamedTeamId == null || membership.TeamId == wanted.NamedTeamId))
            .OrderByDescending(membership => membership.TeamId == wanted.TaskTeamId)
            .ThenBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId)
            .ToListAsync(cancellationToken);
        foreach (TeamMembership seat in seats)
        {
            AssignmentAttempt attempt = await AttemptAsync(seat.TeamId, seat.Role, cancellationToken);
            if (AssignmentRule.Check(attempt) is null)
                return new AssignmentPlacement(seat.TeamId, wanted.PersonId);
        }

        TeamMembership? receiving = seats.FirstOrDefault(seat => seat.Role != TeamRole.Guest);
        if (receiving is not null)
            return new AssignmentPlacement(receiving.TeamId, SuggestedAssigneeId: wanted.PersonId);

        throw new RefusedException(seats.Count > 0 ? Refusal.GuestCannotBeAssigned : Refusal.AssigneeNotInTeam);
    }

    private async Task<AssignmentAttempt> AttemptAsync(long teamId, TeamRole? assigneeRole, CancellationToken cancellationToken)
    {
        TeamRights assigner = await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken);
        bool isLeadOnly = await db.Teams.Where(team => team.Id == teamId).Select(team => team.IsLeadOnly).SingleAsync(cancellationToken);
        return new AssignmentAttempt(assigner, isLeadOnly, assigneeRole);
    }

    /// <summary>The person asked for on a task of a team, and the team of theirs named with them, if any.</summary>
    private readonly record struct Wanted(long TaskTeamId, long PersonId, long? NamedTeamId);
}
