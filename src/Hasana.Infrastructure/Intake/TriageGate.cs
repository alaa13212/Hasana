using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class TriageGate(HasanaDbContext db, ITeamRights rights, ICurrentSession session) : ITriageGate
{
    public async Task<bool> MayTriageAsync(TaskItem task, CancellationToken cancellationToken) =>
        task.IsInIntake && TriageRule.MayTriage(await rights.GetAsync(session.RequirePersonId(), task.AssigneeTeamId!.Value, cancellationToken));

    public async Task<bool> MayClaimAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (!task.IsInIntake)
            return false;

        long teamId = task.AssigneeTeamId!.Value;
        bool isClaimingAllowed = await db.Teams.Where(team => team.Id == teamId).Select(team => team.IsClaimingAllowed).SingleAsync(cancellationToken);
        return TriageRule.MayClaim(await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken), isClaimingAllowed);
    }
}
