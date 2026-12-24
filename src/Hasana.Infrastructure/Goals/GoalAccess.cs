using Hasana.Application.AccessRequests;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalAccess(HasanaDbContext db, ICurrentSession session) : IGoalAccess
{
    public async Task<Goal> RequireReadAsync(long goalId, CancellationToken cancellationToken)
    {
        _ = session.RequirePersonId();
        return await db.Goals.AsNoTracking().Include(goal => goal.Team).Include(goal => goal.Owner).SingleOrDefaultAsync(goal => goal.Id == goalId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownGoal);
    }

    public async Task<GoalRights> ReadRightsAsync(long personId, CancellationToken cancellationToken) =>
        new(await db.ReadTeamTreeAsync(cancellationToken), await db.ReadStandingAsync(personId, cancellationToken));

    public async Task<bool> CanChangeAsync(long? teamId, CancellationToken cancellationToken) =>
        !session.IsAgent && (await ReadRightsAsync(session.RequirePersonId(), cancellationToken)).CanChange(teamId);

    public async Task ChangeAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken)
    {
        RefuseAgents();
        await db.ChangeHoldingGoalAsync(goalId, async () =>
        {
            Goal goal = await db.Goals.SingleOrDefaultAsync(candidate => candidate.Id == goalId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownGoal);
            if (!await CanChangeAsync(goal.TeamId, cancellationToken))
                throw new RefusedException(Refusal.GoalChangeNotAllowed);

            await change(goal);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public void RefuseAgents()
    {
        if (session.IsAgent)
            throw new RefusedException(Refusal.GoalChangeNotForAgents);
    }

    public IQueryable<HiddenListing> HiddenItemsOf(long goalId, ReadScope scope) =>
        db.HiddenAmong(db.GoalConnections.Where(connection => connection.GoalId == goalId).Select(HiddenListing.FROM_GOAL_CONNECTION), scope);
}
