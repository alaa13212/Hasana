using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class AssignmentChangeUndoPart(
    HasanaDbContext db,
    ITaskAccess tasks,
    ITeamRights rights,
    INoticeProducer notices,
    IMyTaskPlaces places,
    ICurrentSession session) : ITaskUndoPart
{
    private static readonly ActivityKind[] ASSIGNMENT_ACTIVITIES =
    [
        ActivityKind.Assigned,
        ActivityKind.AssignedToTeam,
        ActivityKind.Forwarded,
        ActivityKind.HandedOff,
        ActivityKind.ReturnedToIntake,
    ];

    public TaskUndoOrder UndoOrder => TaskUndoOrder.Assignment;

    public async Task<UndoPartInfo?> FindAsync(Guid token, CancellationToken cancellationToken)
    {
        AssignmentChange? change = await db.AssignmentChanges.AsNoTracking().SingleOrDefaultAsync(item => item.Token == token, cancellationToken);
        return change is null ? null : new UndoPartInfo(change.ActorId, change.ExpiresAt, [change.TaskId]);
    }

    public async Task UndoAsync(Guid token, CancellationToken cancellationToken)
    {
        AssignmentChange? change = await db.AssignmentChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken);
        if (change is null)
            return;

        TaskItem task = await tasks.RequireReadAsync(change.TaskId, cancellationToken);
        await RequireMayAssignBeforeTeamAsync(task, change, cancellationToken);
        await RequireUnchangedSinceAsync(task, change, cancellationToken);

        task.UndoAssignmentChange(change);
        if (change.DidDropStartDate && change.StartDateBefore is { } startBefore && task.CheckStartDate(startBefore, task.DueDate) != StartDateFault.None)
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.AddedFollowerIds.Length > 0)
            db.TaskFollowers.RemoveRange(await db.TaskFollowers.Where(follower => follower.TaskId == task.Id && change.AddedFollowerIds.Contains(follower.PersonId)).ToListAsync(cancellationToken));

        if (change.AddedHandOffId is { } handOffId)
            db.HandOffs.RemoveRange(await db.HandOffs.Where(handOff => handOff.Id == handOffId).ToListAsync(cancellationToken));

        if (change.ActivityIds.Length > 0)
            db.TaskActivities.RemoveRange(await db.TaskActivities.Where(entry => change.ActivityIds.Contains(entry.Id)).ToListAsync(cancellationToken));

        await places.GiveSectionsBackAsync(change, cancellationToken);
        db.AssignmentChanges.Remove(change);
    }

    public async Task SendHeldAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await db.AssignmentChanges.SingleOrDefaultAsync(item => item.Token == token && item.IsNoticeHeld, cancellationToken) is { } change)
            await notices.ProduceHeldAsync(change, cancellationToken);
    }

    public async Task ExpireAsync(Guid token, CancellationToken cancellationToken)
    {
        if (await db.AssignmentChanges.SingleOrDefaultAsync(item => item.Token == token, cancellationToken) is not { } change)
            return;

        if (change.IsNoticeHeld)
            await notices.ProduceHeldAsync(change, cancellationToken);

        db.AssignmentChanges.Remove(change);
    }

    /// <summary>Refuses when the caller no longer has assignment rights in the team the task was in before the assignment.</summary>
    private async Task RequireMayAssignBeforeTeamAsync(TaskItem task, AssignmentChange change, CancellationToken cancellationToken)
    {
        long beforeTeamId = change.AssigneeTeamIdBefore ?? task.Project.TeamId;
        TeamRights assigner = await rights.GetAsync(session.RequirePersonId(), beforeTeamId, cancellationToken);
        bool isLeadOnly = await db.Teams.Where(team => team.Id == beforeTeamId).Select(team => team.IsLeadOnly).SingleAsync(cancellationToken);
        if (!AssignmentRule.MayAssign(assigner, isLeadOnly))
            throw new RefusedException(Refusal.AssignmentNotAllowed);
    }

    /// <summary>Refuses when anything the assignment would put back has changed since it was made.</summary>
    private async Task RequireUnchangedSinceAsync(TaskItem task, AssignmentChange change, CancellationToken cancellationToken)
    {
        bool hasChangedState = task.AssigneeId != change.AssigneeIdAfter
                               || task.AssigneeTeamId != change.AssigneeTeamIdAfter
                               || task.SuggestedAssigneeId != change.SuggestedAssigneeIdAfter
                               || task.RequesterId != change.RequesterIdAfter
                               || task.QuestionAskedById != change.QuestionAskedByIdAfter
                               || task.IsClosed != change.IsClosed
                               || task.IsMilestone != change.IsMilestone
                               || change.DidDropStartDate && task.StartDate is not null;
        if (hasChangedState)
            throw new RefusedException(Refusal.UndoChangedSince);

        if (change.ActivityIds.Length == 0)
            return;

        long last = change.ActivityIds.Max();
        bool didDropStart = change.DidDropStartDate;
        bool hasLaterEntry = await db.TaskActivities.AnyAsync(entry => entry.TaskId == task.Id && entry.Id > last
                                                                       && (ASSIGNMENT_ACTIVITIES.Contains(entry.Kind)
                                                                           || didDropStart && entry.Kind == ActivityKind.StartDateChanged), cancellationToken);
        if (hasLaterEntry)
            throw new RefusedException(Refusal.UndoChangedSince);
    }
}
