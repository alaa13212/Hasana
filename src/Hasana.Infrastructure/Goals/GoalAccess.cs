using Hasana.Application.AccessRequests;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalAccess(HasanaDbContext db, ICurrentSession session, IVisibility visibility) : IGoalAccess
{
    public async Task<Goal> RequireReadAsync(long goalId, CancellationToken cancellationToken)
    {
        _ = session.RequirePersonId();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Goals.AsNoTracking().Where(scope.Goals).Include(goal => goal.Team).Include(goal => goal.Owner).SingleOrDefaultAsync(goal => goal.Id == goalId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownGoal);
    }

    public async Task<GoalRights> ReadRightsAsync(long personId, CancellationToken cancellationToken) =>
        new(await db.ReadTeamTreeAsync(cancellationToken), await db.ReadStandingAsync(personId, cancellationToken));

    public async Task<bool> CanChangeAsync(long? teamId, CancellationToken cancellationToken) =>
        !session.IsAgent && (await ReadRightsAsync(session.RequirePersonId(), cancellationToken)).CanChange(teamId);

    public async Task<bool> CanDeleteAsync(long? teamId, CancellationToken cancellationToken) =>
        !session.IsAgent && (await ReadRightsAsync(session.RequirePersonId(), cancellationToken)).CanDelete(teamId);

    public async Task<bool> CanReportAsync(Goal goal, CancellationToken cancellationToken) =>
        await CanChangeAsync(goal.TeamId, cancellationToken) || (!session.IsAgent && goal.TeamId is null && goal.OwnerId == session.RequirePersonId());

    public async Task RequireChangeAsync(long goalId, CancellationToken cancellationToken)
    {
        RefuseAgents();
        await RequireChangeAsync(await RequireReadAsync(goalId, cancellationToken), cancellationToken);
    }

    public async Task ChangeAsReaderAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken)
    {
        RefuseAgents();
        await db.ChangeHoldingGoalAsync(goalId, async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            await change(await db.Goals.Where(scope.Goals).SingleOrDefaultAsync(goal => goal.Id == goalId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownGoal));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task ChangeAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken) =>
        ChangeAsReaderAsync(goalId, async goal =>
        {
            await RequireChangeAsync(goal, cancellationToken);
            await change(goal);
        }, cancellationToken);

    public Task ChangeOpenAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken) =>
        ChangeAsync(goalId, goal =>
        {
            RequireOpen(goal);
            return change(goal);
        }, cancellationToken);

    public Task ChangeValuesAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken) =>
        ChangeAsReaderAsync(goalId, async goal =>
        {
            await RequireReportAsync(goal, Refusal.GoalValueNotAllowed, cancellationToken);
            RequireOpen(goal);
            await change(goal);
        }, cancellationToken);

    public Task ChangeStatusUpdatesAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken) =>
        ChangeAsReaderAsync(goalId, async goal =>
        {
            await RequireReportAsync(goal, Refusal.GoalStatusUpdateNotAllowed, cancellationToken);
            await change(goal);
        }, cancellationToken);

    public void RequireOpen(Goal goal)
    {
        if (goal.IsClosed)
            throw new RefusedException(Refusal.GoalClosed);
    }

    public void RefuseAgents()
    {
        if (session.IsAgent)
            throw new RefusedException(Refusal.GoalChangeNotForAgents);
    }

    public IQueryable<HiddenListing> HiddenItemsOf(long goalId, ReadScope scope) =>
        db.HiddenAmong(db.GoalConnections.Where(connection => connection.GoalId == goalId).Select(HiddenListing.FROM_GOAL_CONNECTION), scope);

    private async Task RequireChangeAsync(Goal goal, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(goal.TeamId, cancellationToken))
            throw new RefusedException(Refusal.GoalChangeNotAllowed);
    }

    /// <summary>Refuses with <paramref name="refusal" /> unless <see cref="CanReportAsync" />.</summary>
    private async Task RequireReportAsync(Goal goal, Refusal refusal, CancellationToken cancellationToken)
    {
        if (!await CanReportAsync(goal, cancellationToken))
            throw new RefusedException(refusal);
    }
}
