using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TeamQueryExtensions
{
    /// <summary>The teams that take work.</summary>
    public static IQueryable<Team> InUse(this IQueryable<Team> teams) => teams.Where(team => team.RetiredAt == null);

    /// <summary>The teams that take work, by name.</summary>
    public static Task<List<Team>> ReadTeamsInUseAsync(this HasanaDbContext db, CancellationToken cancellationToken) =>
        db.Teams.AsNoTracking().InUse().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);

    /// <summary>The tasks assigned through the teams with <paramref name="teamIds" /> or, through none, in their projects; subtasks with their parent's assignee are left out unless they are Milestones.</summary>
    public static IQueryable<TaskItem> WorkOf(this HasanaDbContext db, long[] teamIds)
    {
        Expression<Func<TaskItem, bool>> isMilestone = task => task.IsMilestone;
        return db.Tasks.Where(task => teamIds.Contains(task.AssigneeTeamId ?? task.Project.TeamId)).Where(isMilestone.Or(TaskItem.IS_WORK_OF_ITS_OWN));
    }

    /// <summary>The ids of the retired teams among those with <paramref name="teamIds" />.</summary>
    public static async Task<HashSet<long>> ReadRetiredTeamsAsync(this HasanaDbContext db, long[] teamIds, CancellationToken cancellationToken) =>
        (await db.Teams.Where(team => teamIds.Contains(team.Id) && team.RetiredAt != null).Select(team => team.Id).ToListAsync(cancellationToken)).ToHashSet();

    /// <summary>Whether the team with <paramref name="teamId" /> is retired; false for none.</summary>
    public static Task<bool> IsTeamRetiredAsync(this HasanaDbContext db, long? teamId, CancellationToken cancellationToken) =>
        db.Teams.AnyAsync(team => team.Id == teamId && team.RetiredAt != null, cancellationToken);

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

    /// <summary>
    ///     As <see cref="RequireTeamsInUseAsync" />, for the teams the open tasks among <paramref name="taskIds" /> are given to or, when to none, whose projects own them, and those the tasks
    ///     wait on for a review or decision.
    /// </summary>
    public static async Task RequireOpenTasksOfTeamsInUseAsync(this HasanaDbContext db, long[] taskIds, CancellationToken cancellationToken) =>
        await db.RequireTeamsInUseAsync((await db.ReadTeamsOfOpenTasksAsync(taskIds, cancellationToken)).Select(work => work.TeamId), cancellationToken);

    /// <summary>The teams that <see cref="RequireOpenTasksOfTeamsInUseAsync" /> asks about, each with the task that names it.</summary>
    public static async Task<HashSet<AskedTeam>> ReadTeamsOfOpenTasksAsync(this HasanaDbContext db, long[] taskIds, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> open = db.Tasks.Where(task => taskIds.Contains(task.Id) && task.ClosedAt == null);
        IQueryable<AskedTeam> asked = db.TeamsAskedToReview().Concat(db.TeamsAskedToDecide());
        return (await open.Select(task => new AskedTeam { TaskId = task.Id, TeamId = task.AssigneeTeamId ?? task.Project.TeamId })
            .Union(asked.Where(ask => open.Any(task => task.Id == ask.TaskId))).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>The teams that reviews wait on, themselves or for one of their people. Take it into a local variable before using it inside another query, which cannot translate the call.</summary>
    public static IQueryable<AskedTeam> TeamsAskedToReview(this HasanaDbContext db) =>
        db.Deliverables.Where(deliverable => deliverable.IsAwaited && deliverable.TeamId != null).Select(deliverable => new AskedTeam { TaskId = deliverable.Review.TaskId, TeamId = deliverable.TeamId!.Value })
            .Concat(db.ReviewReviewers.Where(reviewer => reviewer.IsAwaited && reviewer.TeamId != null).Select(reviewer => new AskedTeam { TaskId = reviewer.Deliverable.Review.TaskId, TeamId = reviewer.TeamId!.Value }));

    /// <summary>The teams that decisions wait on; used as <see cref="TeamsAskedToReview" /> is.</summary>
    public static IQueryable<AskedTeam> TeamsAskedToDecide(this HasanaDbContext db) =>
        db.DecisionRounds.Where(round => round.EndedAt == null && round.TeamId != null).Select(round => new AskedTeam { TaskId = round.Request.TaskId, TeamId = round.TeamId!.Value });

    /// <summary>Keeps the team with <paramref name="teamId" /> from being deleted or retired until the open transaction ends; false when it is gone.</summary>
    public static async Task<bool> TryHoldTeamAsync(this HasanaDbContext db, long teamId, CancellationToken cancellationToken) =>
        (await db.HoldTeamsAsync([teamId], cancellationToken)).Count > 0;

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
        db.Database.SqlQuery<HeldTeam>($"SELECT retired_at FROM teams WHERE id = ANY({ids}) ORDER BY id FOR KEY SHARE").ToListAsync(cancellationToken);

    /// <summary>A team that stays as it is until the open transaction ends.</summary>
    private sealed record HeldTeam(DateTimeOffset? RetiredAt);
}
