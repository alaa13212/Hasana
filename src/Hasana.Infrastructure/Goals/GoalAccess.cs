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

    public async Task<bool> CanSetValuesAsync(Goal goal, CancellationToken cancellationToken) =>
        await CanChangeAsync(goal.TeamId, cancellationToken) || (!session.IsAgent && goal.TeamId is null && goal.OwnerId == session.RequirePersonId());

    public async Task RequireChangeAsync(long goalId, CancellationToken cancellationToken)
    {
        RefuseAgents();
        await RequireChangeAsync(await RequireReadAsync(goalId, cancellationToken), cancellationToken);
    }

    public Task ChangeAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(goalId, async goal =>
        {
            await RequireChangeAsync(goal, cancellationToken);
            await change(goal);
        }, cancellationToken);

    public Task ChangeValuesAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken) =>
        ChangeHoldingAsync(goalId, async goal =>
        {
            if (!await CanSetValuesAsync(goal, cancellationToken))
                throw new RefusedException(Refusal.GoalValueNotAllowed);

            await change(goal);
        }, cancellationToken);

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

    /// <summary>Runs <paramref name="change" /> on the goal with <paramref name="goalId" />, tracked, while holding its row, then saves; refuses agents and a goal the caller may not read.</summary>
    private async Task ChangeHoldingAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken)
    {
        RefuseAgents();
        await db.ChangeHoldingGoalAsync(goalId, async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            await change(await db.Goals.Where(scope.Goals).SingleOrDefaultAsync(goal => goal.Id == goalId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownGoal));
            await db.SaveChangesAsync(cancellationToken);
        });
    }
}
