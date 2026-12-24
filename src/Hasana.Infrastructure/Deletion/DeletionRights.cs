using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletionRights(HasanaDbContext db, ITeamRights teams, ICurrentSession session, ICurrentPerson currentPerson) : IDeletionRights
{
    public async Task<bool> MayDeleteTaskAsync(TaskItem task, CancellationToken cancellationToken) =>
        (await FindDeletableAsync([task], cancellationToken)).Contains(task.Id);

    public async Task<IReadOnlySet<long>> FindDeletableAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken)
    {
        if (await currentPerson.IsWorkspaceAdminAsync(cancellationToken))
            return tasks.Select(task => task.Id).ToHashSet();

        long me = session.RequirePersonId();
        long[] unrequestedIds = tasks.Where(task => task.RequesterId is null).Select(task => task.Id).ToArray();
        HashSet<long> createdIds = (await db.CreationsOf(unrequestedIds).Where(entry => entry.ActorId == me).Select(entry => entry.TaskId).ToListAsync(cancellationToken)).ToHashSet();
        IReadOnlyDictionary<long, TeamRights> teamRights = await teams.GetEachAsync(me, tasks.Select(task => task.AssigningTeamId).Distinct(), cancellationToken);
        return tasks.Where(task => task.RequesterId == me || createdIds.Contains(task.Id) || teamRights[task.AssigningTeamId].Has(TeamRight.Dispatch)).Select(task => task.Id).ToHashSet();
    }

    public async Task<bool> MayDeleteOwnedByAsync(long teamId, CancellationToken cancellationToken) =>
        await currentPerson.IsWorkspaceAdminAsync(cancellationToken) || (await teams.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(TeamRight.Lead);
}
