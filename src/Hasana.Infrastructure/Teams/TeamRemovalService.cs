using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamRemovalService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITeamHindrances hindrances,
    ITeamUseReader uses,
    IRuleChecks ruleChecks,
    IRuleGoneNames ruleNames,
    IDepartedGoalOwners goalOwners,
    ILiveReach reach,
    ICurrentPerson currentPerson,
    IChangeList changeList,
    TimeProvider clock) : ITeamRemovalService
{
    public async Task<TeamRemovalCheck> CheckAsync(long teamId, TeamRemoval removal, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.RequireTeamAsync(teamId, cancellationToken);
        return TeamRemovalCheck.From(await hindrances.FindAsync(teamId, removal, cancellationToken), await uses.ReadAsync(teamId, cancellationToken));
    }

    public Task DeleteAsync(long teamId, CancellationToken cancellationToken) => ChangeAsync(teamId, async held =>
    {
        await RefuseIfHinderedAsync(teamId, TeamRemoval.Delete, cancellationToken);
        db.GoneTeams.Add(new GoneTeam { Id = teamId, Name = held.Team.Name });
        Record(held, TeamStanding.Deleted);
        await changes.SaveSoFarAsync(cancellationToken);
        await uses.ForgetAsync(teamId, cancellationToken);
        await ruleNames.KeepKindsAsync(teamId, cancellationToken);
        await ForgetInImportAsync(teamId, cancellationToken);
        await changes.SaveSoFarAsync(cancellationToken);
        long[] kindIds = await db.DeliverableKinds.Where(kind => kind.TeamId == teamId).Select(kind => kind.Id).ToArrayAsync(cancellationToken);
        await ruleChecks.QueueUsersAsync(new NamedThings(RuleThing.DeliverableKind, kindIds), cancellationToken);
        db.Teams.Remove(held.Team);
        await changes.SaveSoFarAsync(cancellationToken);
        await goalOwners.ClearAsync(held.MemberIds, [], cancellationToken);
    }, cancellationToken);

    public Task RetireAsync(long teamId, CancellationToken cancellationToken) => ChangeAsync(teamId, async held =>
    {
        if (held.Team.IsRetired)
            return;

        await RefuseIfHinderedAsync(teamId, TeamRemoval.Retire, cancellationToken);
        Record(held, TeamStanding.Retired);
        held.Team.RetiredAt = clock.GetUtcNow();
    }, cancellationToken);

    public Task BringBackAsync(long teamId, CancellationToken cancellationToken) => ChangeAsync(teamId, async held =>
    {
        if (!held.Team.IsRetired)
            return;

        if (held.Team.ParentId is { } parentId && await db.HoldIsRetiredAsync(parentId, cancellationToken))
            throw new RefusedException(Refusal.ParentTeamRetired);

        Record(held, TeamStanding.InUse);
        held.Team.RetiredAt = null;
    }, cancellationToken);

    /// <summary>
    ///     Runs <paramref name="decide" /> on the team with <paramref name="teamId" /> for a workspace admin while nothing is given to it and no import is loading, then has the Rules that name it
    ///     or assign someone in it checked; those that name a deliverable kind of a deleted one too.
    /// </summary>
    private Task ChangeAsync(long teamId, Func<HeldTeam, Task> decide, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        await db.RefuseWhileLoadingAsync(cancellationToken);
        await changes.ChangeTeamStandingAsync(teamId, async () =>
        {
            long[] memberIds = await db.TeamMemberships.Where(membership => membership.TeamId == teamId).Select(membership => membership.PersonId).ToArrayAsync(cancellationToken);
            Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
            await db.HoldPeopleForAsync(admin.Id, memberIds, cancellationToken);
            await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
            Team team = await db.Teams.SingleOrDefaultAsync(candidate => candidate.Id == teamId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownTeam);
            List<long> ruleIds = await db.Rules.UsingTeams([teamId]).Select(rule => rule.Id).ToListAsync(cancellationToken);
            await reach.RecordTeamAsync(db, teamId, cancellationToken);
            await decide(new HeldTeam(team, admin, memberIds));
            await ruleChecks.QueueAsync(ruleIds, cancellationToken);
        }, cancellationToken);
    });

    private async Task RefuseIfHinderedAsync(long teamId, TeamRemoval removal, CancellationToken cancellationToken)
    {
        IReadOnlyList<TeamHindrance> found = await hindrances.FindAsync(teamId, removal, cancellationToken);
        if (found.Count > 0)
            throw new TeamRemovalRefusedException(new TeamRemovalRefusal(removal == TeamRemoval.Delete ? Refusal.TeamNotEmpty : Refusal.TeamHasOpenWork, found));
    }

    /// <summary>Has the import from Asana put nothing in the team with <paramref name="teamId" />, in what is mapped and in what was loaded.</summary>
    private async Task ForgetInImportAsync(long teamId, CancellationToken cancellationToken)
    {
        await db.ProjectMappings.Where(row => row.TeamId == teamId).ExecuteUpdateAsync(set => set.SetProperty(row => row.TeamId, (long?)null), cancellationToken);
        await db.AsanaPortfolios.Where(row => row.TeamId == teamId).ExecuteUpdateAsync(set => set.SetProperty(row => row.TeamId, (long?)null), cancellationToken);
        await db.AsanaGoalTeams.Where(row => row.TeamId == teamId).ExecuteUpdateAsync(set => set.SetProperty(row => row.TeamId, (long?)null), cancellationToken);
        await db.ImportLoadPortfolios.Where(row => row.TeamId == teamId).ExecuteUpdateAsync(set => set.SetProperty(row => row.TeamId, (long?)null), cancellationToken);
        await db.ImportLoadGoals.Where(row => row.TeamId == teamId).ExecuteUpdateAsync(set => set.SetProperty(row => row.TeamId, (long?)null), cancellationToken);
    }

    /// <summary>Lists in the change list that <paramref name="held" /> goes from what it is to <paramref name="standing" />.</summary>
    private void Record(HeldTeam held, TeamStanding standing)
    {
        TeamStanding before = held.Team.IsRetired ? TeamStanding.Retired : TeamStanding.InUse;
        changeList.Add(held.Admin, new OrganisationSettingChange { Setting = OrganisationSetting.TeamStanding, From = [held.Team.Name, before.ToString()], To = [held.Team.Name, standing.ToString()] });
    }

    /// <summary>The team being changed, the workspace admin who changes it and the ids of its members.</summary>
    private readonly record struct HeldTeam(Team Team, Person Admin, long[] MemberIds);
}
