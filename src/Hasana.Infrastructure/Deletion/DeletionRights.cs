using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletionRights(HasanaDbContext db, ITeamRights teams, ICurrentSession session, ICurrentPerson currentPerson) : IDeletionRights
{
    public async Task<bool> MayDeleteTaskAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        if (await currentPerson.IsWorkspaceAdminAsync(cancellationToken) || await IsRequesterOrCreatorAsync(task, me, cancellationToken))
            return true;

        return (await teams.GetAsync(me, task.AssigningTeamId, cancellationToken)).Has(TeamRight.Dispatch);
    }

    public async Task<bool> MayDeleteProjectAsync(Project project, CancellationToken cancellationToken) =>
        await currentPerson.IsWorkspaceAdminAsync(cancellationToken) || (await teams.GetAsync(session.RequirePersonId(), project.TeamId, cancellationToken)).Has(TeamRight.Lead);

    private async Task<bool> IsRequesterOrCreatorAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (task.RequesterId is { } requesterId)
            return requesterId == personId;

        return await db.TaskActivities.AnyAsync(entry => entry.TaskId == task.Id && (entry.Kind == ActivityKind.Created || entry.Kind == ActivityKind.CreatedByRepeat) && entry.ActorId == personId, cancellationToken);
    }
}
