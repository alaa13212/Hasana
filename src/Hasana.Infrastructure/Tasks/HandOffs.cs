using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class HandOffs(HasanaDbContext db, IActivityLog activity, ICurrentSession session, IAutomaticFollowing following) : IHandOffs
{
    public async Task<bool> RecordAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        if (!task.IsHandOff(personId, placement))
            return false;

        long fromId = task.AssigneeTeamId!.Value;
        Dictionary<long, string> names = await db.Teams.Where(team => team.Id == fromId || team.Id == placement.TeamId)
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        await following.FollowAsync(task, personId, cancellationToken);
        task.HandOffs.Add(new HandOff { PersonId = personId, TeamId = fromId });
        activity.Record(task, new ActivityChange(ActivityKind.HandedOff, names[fromId], names[placement.TeamId], placement.TeamId));
        return true;
    }
}
