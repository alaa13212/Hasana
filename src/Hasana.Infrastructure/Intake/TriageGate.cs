using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class TriageGate(HasanaDbContext db, IChangeActor actor, ISharedReads reads) : ITriageGate
{
    public async Task<bool> MayTriageAsync(TaskItem task, CancellationToken cancellationToken) =>
        task.IsInIntake && TriageRule.MayTriage(await actor.RightsInAsync(task.AssigneeTeamId!.Value, cancellationToken));

    public async Task<bool> MayClaimAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (!task.IsInIntake)
            return false;

        long teamId = task.AssigneeTeamId!.Value;
        bool isClaimingAllowed = await reads.OnceAsync((nameof(Team.IsClaimingAllowed), teamId),
            () => db.Teams.Where(team => team.Id == teamId).Select(team => team.IsClaimingAllowed).SingleAsync(cancellationToken));
        return TriageRule.MayClaim(await actor.RightsInAsync(teamId, cancellationToken), isClaimingAllowed);
    }

    public async Task<IntakeRights> ReadRightsAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken)
    {
        Dictionary<long, long> waiting = tasks.Where(task => task.IsInIntake).ToDictionary(task => task.Id, task => task.AssigneeTeamId!.Value);
        long[] teamIds = waiting.Values.Distinct().ToArray();
        IReadOnlyDictionary<long, TeamRights> rights = await actor.RightsInEachAsync(teamIds, cancellationToken);
        HashSet<long> claiming = (await db.Teams.Where(team => teamIds.Contains(team.Id) && team.IsClaimingAllowed).Select(team => team.Id).ToListAsync(cancellationToken)).ToHashSet();
        return new IntakeRights(
            waiting.Where(task => TriageRule.MayTriage(rights[task.Value])).Select(task => task.Key).ToHashSet(),
            waiting.Where(task => TriageRule.MayClaim(rights[task.Value], claiming.Contains(task.Value))).Select(task => task.Key).ToHashSet());
    }
}
