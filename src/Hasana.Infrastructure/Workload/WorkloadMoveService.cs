using Hasana.Application.Refusals;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;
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
    IWorkloadAccess access,
    ICurrentSession session) : IWorkloadMoveService
{
    public async Task<WorkloadMoveChoices> GetChoicesAsync(WorkloadTaskQuery query, CancellationToken cancellationToken)
    {
        WorkloadOpeningBase opening = await access.RequireOpenAsync(query.Scope, cancellationToken);
        TaskItem task = await RequireInViewAsync(opening, query.TaskId, cancellationToken);
        Refusal? datesRefusal = await RefusalOfAsync(() => tasks.RequireMayChangeDatesAsync(task, cancellationToken));
        long[] teamIds = await opening.ReadGroupTeamIdsAsync(cancellationToken);
        List<WorkloadReassignChoice> seats = [];
        foreach (TeamChoice team in (await taskService.GetDestinationsAsync(task.Id, cancellationToken)).Where(team => teamIds.Contains(team.Id)))
        {
            foreach (PersonSummary person in team.People)
            {
                WorkloadSeat seat = new(team.Id, person.Id);
                Placing placing = (await PlacingAsync(task, seat, cancellationToken)).AskingFormOf(team);
                seats.Add(new WorkloadReassignChoice(seat, person, placing.IsSuggested, placing.Refusal));
            }
        }

        return new WorkloadMoveChoices(datesRefusal, seats);
    }

    public async Task<WorkloadMoveResult> MoveAsync(WorkloadMoveForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (Math.Abs(form.Days) > WorkloadMoveForm.MAX_DAYS)
            throw new RefusedException(Refusal.WorkloadMoveTooFar);

        WorkloadOpeningBase opening = await access.RequireOpenAsync(form.Scope, cancellationToken);
        WorkloadMoveResult result = new(new DateChangeResult(), false);
        await changes.ChangeTogetherAsync(async () =>
        {
            TaskItem task = await RequireInViewAsync(opening, form.TaskId, cancellationToken);
            DateChangeResult moved = form.Days == 0 || task.DueDate is null ? new DateChangeResult() : await dates.ChangeDatesAsync(MovedDates(task, form.Days), cancellationToken);
            bool isSuggested = false;
            AssignmentChangeResult? assigned = null;
            if (form.Seat is { } seat && (seat.PersonId != task.AssigneeId || seat.TeamId != task.AssigneeTeamId))
            {
                DateChangeTicket? shared = moved.UndoToken is { } token && moved.UndoExpiresAt is { } expiresAt
                    ? new DateChangeTicket(token, session.RequirePersonId(), expiresAt, IsNoticeHeld: true)
                    : null;
                AssignTaskForm assignment = AssignmentOf(task.Id, seat);
                assignment.DueDate = moved.Due.To;
                assignment.IsNoticeHeld = true;
                assigned = await hands.AssignAsync(assignment, shared, cancellationToken);
                isSuggested = assigned.IsInIntake;
            }

            result = new WorkloadMoveResult(moved, isSuggested, assigned);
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

    /// <summary>
    ///     The task, when a project of the Workload's view lists it or it waits in an Intake the Workload shows; refuses with
    ///     <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.OtherWorkNotMoved" />.
    /// </summary>
    private async Task<TaskItem> RequireInViewAsync(WorkloadOpeningBase opening, long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (task.IsInIntake && opening.IntakeTeamIds.Contains(task.AssigneeTeamId!.Value))
            return task;

        IQueryable<long> viewed = opening.ViewedProjectIds;
        if (!await db.TaskListings().AnyAsync(listing => listing.TaskId == taskId && viewed.Contains(listing.ProjectId), cancellationToken))
            throw new RefusedException(Refusal.OtherWorkNotMoved);

        return task;
    }

    /// <summary>What assigning the task to <paramref name="seat" /> does, as the assignment itself decides it.</summary>
    private async Task<Placing> PlacingAsync(TaskItem task, WorkloadSeat seat, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = default;
        Refusal? refusal = await RefusalOfAsync(async () => placement = await hands.PlaceAsync(task, AssignmentOf(task.Id, seat), cancellationToken));
        return new Placing(refusal is null && placement.AssigneeId is null, refusal);
    }

    private static AssignTaskForm AssignmentOf(long taskId, WorkloadSeat seat) =>
        new() { TaskId = taskId, PersonId = seat.PersonId, TeamId = seat.TeamId };

    /// <summary>Why <paramref name="check" /> refuses, or null when it does not.</summary>
    private static async Task<Refusal?> RefusalOfAsync(Func<Task> check)
    {
        try
        {
            await check();
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    /// <summary>Where assigning a task to a seat takes it: refused with <paramref name="Refusal" />, or to the seat's Intake when <paramref name="IsSuggested" />.</summary>
    private sealed record Placing(bool IsSuggested, Refusal? Refusal)
    {
        /// <summary>The place, refused when <paramref name="team" />, whose seat it is, takes the task only through a Form.</summary>
        public Placing AskingFormOf(TeamChoice team) => IsSuggested && team.IsFormRequired ? new Placing(false, Application.Refusals.Refusal.FormRequired) : this;
    }
}
