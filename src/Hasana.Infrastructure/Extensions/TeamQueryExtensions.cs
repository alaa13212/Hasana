using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamQueryExtensions
{
    /// <summary>Refuses with <see cref="Refusal.UnknownTeam" /> unless a team has <paramref name="teamId" />.</summary>
    public static async Task RequireTeamAsync(this HasanaDbContext db, long? teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);
    }

    /// <summary>As <see cref="RequireTeamsInUseAsync" />, for one team.</summary>
    public static Task RequireTeamInUseAsync(this HasanaDbContext db, long teamId, CancellationToken cancellationToken) => db.RequireTeamsInUseAsync([teamId], cancellationToken);

    /// <summary>
    ///     Refuses with <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.TeamRetired" /> unless each of <paramref name="teamIds" /> is a team that takes work, and keeps them from being
    ///     deleted or retired until the open transaction ends.
    /// </summary>
    public static async Task RequireTeamsInUseAsync(this HasanaDbContext db, IEnumerable<long> teamIds, CancellationToken cancellationToken)
    {
        long[] ids = teamIds.Distinct().ToArray();
        if (ids.Length == 0)
            return;

        List<HeldTeam> held = await db.HoldTeamsAsync(ids, cancellationToken);
        if (held.Count < ids.Length)
            throw new RefusedException(Refusal.UnknownTeam);

        if (held.Exists(team => team.RetiredAt is not null))
            throw new RefusedException(Refusal.TeamRetired);
    }

    /// <summary>Whether the team with <paramref name="teamId" /> is retired, which stays so until the open transaction ends.</summary>
    public static async Task<bool> HoldIsRetiredAsync(this HasanaDbContext db, long teamId, CancellationToken cancellationToken) =>
        (await db.HoldTeamsAsync([teamId], cancellationToken)).Exists(team => team.RetiredAt is not null);

    /// <summary>As <see cref="RequireTeamsInUseAsync" />, for the teams the open tasks among <paramref name="taskIds" /> are given to or, when to none, whose projects own them.</summary>
    public static async Task RequireOpenTasksOfTeamsInUseAsync(this HasanaDbContext db, long[] taskIds, CancellationToken cancellationToken) =>
        await db.RequireTeamsInUseAsync(await db.Tasks.Where(task => taskIds.Contains(task.Id) && task.ClosedAt == null).Select(task => task.AssigneeTeamId ?? task.Project.TeamId).Distinct().ToListAsync(cancellationToken), cancellationToken);

    /// <summary>Whether a person's teams, as <paramref name="tree" /> places them, let them work on the projects of the team with <paramref name="teamId" />.</summary>
    public static Expression<Func<Person, bool>> WorksOnProjectsOf(this HasanaDbContext db, long teamId, TeamTree tree)
    {
        long[] teamIdsAbove = tree.AncestorsOf(teamId).ToArray();
        TeamRole[] ownRoles = RolesWorkingFrom(teamId);
        TeamRole[] rolesAbove = teamIdsAbove.Length > 0 ? RolesWorkingFrom(teamIdsAbove[0]) : [];
        return person => db.TeamMemberships.Any(membership => membership.PersonId == person.Id
                                                              && ((membership.TeamId == teamId && ownRoles.Contains(membership.Role))
                                                                  || (teamIdsAbove.Contains(membership.TeamId) && rolesAbove.Contains(membership.Role))));

        // The roles that, held in one team, let a person work on the projects of the owning team.
        TeamRole[] RolesWorkingFrom(long heldInId) => Enum.GetValues<TeamRole>()
            .Where(role => tree.RightsIn(teamId, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [heldInId] = role })).Has(TeamRight.WorkOnProjects))
            .ToArray();
    }

    private static Task<List<HeldTeam>> HoldTeamsAsync(this HasanaDbContext db, long[] ids, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<HeldTeam>($"SELECT id, retired_at FROM teams WHERE id = ANY({ids}) ORDER BY id FOR KEY SHARE").ToListAsync(cancellationToken);

    /// <summary>A team that stays as it is until the open transaction ends.</summary>
    private sealed record HeldTeam(long Id, DateTimeOffset? RetiredAt);
}
