using Hasana.Application.SignIn;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class IntakeArrivals(HasanaDbContext db, IActivityLog activity, INoticeProducer notices, ICurrentSession session, IHandOffs handOffs, IAutomaticFollowing following) : IIntakeArrivals
{
    public async Task SendAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        bool isLanding = task.AssigneeTeamId != placement.TeamId || task.AssigneeId is not null;
        bool isForward = task.IsInIntake && task.AssigneeTeamId != placement.TeamId;
        if (isForward)
            placement = placement with { SuggestedAssigneeId = placement.SuggestedAssigneeId ?? task.SuggestedAssigneeId };

        if (!isLanding && task.SuggestedAssigneeId == placement.SuggestedAssigneeId)
            return;

        if (task.RequesterId is null)
        {
            task.RequesterId = session.RequirePersonId();
            await following.FollowAsync(task, task.RequesterId.Value, cancellationToken);
        }

        if (!await handOffs.RecordAsync(task, placement, cancellationToken))
        {
            string? from = isForward ? await NameOfAsync(task.AssigneeTeamId!.Value, cancellationToken) : null;
            ActivityKind kind = isForward ? ActivityKind.Forwarded : ActivityKind.AssignedToTeam;
            activity.Record(task, new ActivityChange(kind, from, await NameOfAsync(placement.TeamId, cancellationToken), placement.TeamId));
        }

        if (isLanding)
            await notices.ProduceLandedAsync(task, placement.TeamId, cancellationToken);

        task.Place(placement);
    }

    private Task<string> NameOfAsync(long teamId, CancellationToken cancellationToken) =>
        db.Teams.Where(team => team.Id == teamId).Select(team => team.Name).SingleAsync(cancellationToken);
}
