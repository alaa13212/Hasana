using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Workload;

internal sealed class WorkloadMoveService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    ITaskHands hands,
    ITaskService taskService,
    ITaskDateService dates,
    ITeamRights rights,
    IVisibility visibility,
    ICurrentSession session) : IWorkloadMoveService
{
    public async Task<WorkloadMoveChoices> GetChoicesAsync(WorkloadTaskQuery query, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await db.ReadWorkloadTeamsAsync(query.TeamId, session.RequirePersonId(), cancellationToken);
        TaskItem task = await RequireInViewAsync(shown, query.TaskId, cancellationToken);
        bool canAssign = await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken);
        long[] teamIds = shown.Ids;
        List<WorkloadSeat> seats = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .Select(membership => new WorkloadSeat(membership.TeamId, membership.PersonId))
            .ToListAsync(cancellationToken);
        Dictionary<long, HashSet<long>> assignable = new();
        if (canAssign)
        {
            foreach (long teamId in teamIds)
                assignable[teamId] = (await hands.ListAssignableAsync(teamId, cancellationToken)).Select(person => person.Id).ToHashSet();
        }

        return new WorkloadMoveChoices(await DatesRefusalAsync(task, cancellationToken), seats
            .Select(seat => canAssign
                ? new WorkloadReassignChoice(seat, !assignable[seat.TeamId].Contains(seat.PersonId))
                : new WorkloadReassignChoice(seat, false, Refusal.AssignmentNotAllowed))
            .ToList());
    }

    public async Task<WorkloadMoveResult> MoveAsync(WorkloadMoveForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (Math.Abs(form.Days) > WorkloadMoveForm.MAX_DAYS)
            throw new RefusedException(Refusal.WorkloadMoveTooFar);

        TeamSubtree shown = await db.ReadWorkloadTeamsAsync(form.TeamId, session.RequirePersonId(), cancellationToken);
        WorkloadMoveResult result = new(new DateChangeResult(), false);
        await changes.ChangeTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await RequireInViewAsync(shown, form.TaskId, cancellationToken);
            DateChangeResult moved = form.Days == 0 || task.DueDate is null ? new DateChangeResult() : await dates.ChangeDatesAsync(MovedDates(task, form.Days), cancellationToken);
            bool isSuggested = false;
            if (form.Seat is { } seat && (seat.PersonId != task.AssigneeId || seat.TeamId != task.AssigneeTeamId))
            {
                await taskService.AssignTaskAsync(new AssignTaskForm { TaskId = task.Id, PersonId = seat.PersonId, TeamId = seat.TeamId }, cancellationToken);
                isSuggested = await db.Tasks.Where(item => item.Id == form.TaskId).Select(item => item.AssigneeId == null).SingleAsync(cancellationToken);
            }

            result = new WorkloadMoveResult(moved, isSuggested);
        }, cancellationToken);
        return result;
    }

    /// <summary>Both of the task's dates moved by <paramref name="days" />, with their notices held for Undo.</summary>
    private static ChangeDatesForm MovedDates(TaskItem task, int days) => new()
    {
        TaskId = task.Id,
        Due = new DateUpdate(task.DueDate!.Value.AddDays(days)),
        Start = task.StartDate is { } start ? new DateUpdate(start.AddDays(days)) : null,
        IsNoticeHeld = true,
    };

    /// <summary>The task, read for change, when a project of the Workload's view lists it; refuses with <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.OtherWorkNotMoved" />.</summary>
    private async Task<TaskItem> RequireInViewAsync(TeamSubtree shown, long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> viewed = db.WorkloadViewProjectIds(scope, shown.Ids);
        if (!await db.TaskListings().AnyAsync(listing => listing.TaskId == taskId && viewed.Contains(listing.ProjectId), cancellationToken))
            throw new RefusedException(Refusal.OtherWorkNotMoved);

        return task;
    }

    /// <summary>Why the caller may not move the task's dates, or null when they may.</summary>
    private async Task<Refusal?> DatesRefusalAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed)
            return Refusal.ClosedTaskDatesNotChanged;

        long callerId = session.RequirePersonId();
        TeamRights teamRights = await rights.GetAsync(callerId, task.AssigningTeamId, cancellationToken);
        return task.MayChangeDueDate(callerId, teamRights) ? null : Refusal.DueDateNotAllowed;
    }
}
