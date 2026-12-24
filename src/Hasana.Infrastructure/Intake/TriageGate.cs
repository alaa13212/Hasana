using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class TriageGate(HasanaDbContext db, IChangeActor actor) : ITriageGate
{
    public async Task<bool> MayTriageAsync(TaskItem task, CancellationToken cancellationToken) =>
        task.IsInIntake && TriageRule.MayTriage(await actor.RightsInAsync(task.AssigneeTeamId!.Value, cancellationToken));

    public async Task<bool> MayClaimAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (!task.IsInIntake)
            return false;

        long teamId = task.AssigneeTeamId!.Value;
        bool isClaimingAllowed = await db.Teams.Where(team => team.Id == teamId).Select(team => team.IsClaimingAllowed).SingleAsync(cancellationToken);
        return TriageRule.MayClaim(await actor.RightsInAsync(teamId, cancellationToken), isClaimingAllowed);
    }
}
