using Hasana.Application.Refusals;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Application.Workload;
using Hasana.Domain.Tasks;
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
    IVisibility visibility,
    IWorkloadAccess access) : IWorkloadMoveService
{
    public async Task<WorkloadMoveChoices> GetChoicesAsync(WorkloadTaskQuery query, CancellationToken cancellationToken)
    {
        TeamSubtree shown = await access.RequireTeamsAsync(query.TeamId, cancellationToken);
        TaskItem task = await RequireInViewAsync(shown, query.TaskId, cancellationToken);
        Refusal? datesRefusal = await RefusalOfAsync(() => tasks.RequireMayChangeDatesAsync(task, cancellationToken));
        long[] teamIds = shown.Ids;
        List<WorkloadReassignChoice> seats = [];
        foreach (TeamChoice team in (await taskService.GetDestinationsAsync(task.Id, cancellationToken)).Where(team => teamIds.Contains(team.Id)))
        {
            foreach (PersonSummary person in team.People)
                seats.Add(await ChoiceOfAsync(task, new WorkloadSeat(team.Id, person.Id), cancellationToken));
        }

        return new WorkloadMoveChoices(datesRefusal, seats);
    }

    public async Task<WorkloadMoveResult> MoveAsync(WorkloadMoveForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (Math.Abs(form.Days) > WorkloadMoveForm.MAX_DAYS)
            throw new RefusedException(Refusal.WorkloadMoveTooFar);

        TeamSubtree shown = await access.RequireTeamsAsync(form.TeamId, cancellationToken);
        WorkloadMoveResult result = new(new DateChangeResult(), false);
        await changes.ChangeTogetherAsync(async () =>
        {
            TaskItem task = await RequireInViewAsync(shown, form.TaskId, cancellationToken);
            DateChangeResult moved = form.Days == 0 || task.DueDate is null ? new DateChangeResult() : await dates.ChangeDatesAsync(MovedDates(task, form.Days), cancellationToken);
            bool isSuggested = false;
            if (form.Seat is { } seat && (seat.PersonId != task.AssigneeId || seat.TeamId != task.AssigneeTeamId))
            {
                await taskService.AssignTaskAsync(AssignmentOf(task.Id, seat), cancellationToken);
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

    /// <summary>
    ///     The task, when a project of the Workload's view lists it or it waits in the Intake of a team the Workload shows; refuses with
    ///     <see cref="Refusal.UnknownTask" /> or <see cref="Refusal.OtherWorkNotMoved" />.
    /// </summary>
    private async Task<TaskItem> RequireInViewAsync(TeamSubtree shown, long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (task.IsInIntake && shown.Ids.Contains(task.AssigneeTeamId!.Value))
            return task;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> viewed = access.ViewProjectIds(scope, shown.Ids);
        if (!await db.TaskListings().AnyAsync(listing => listing.TaskId == taskId && viewed.Contains(listing.ProjectId), cancellationToken))
            throw new RefusedException(Refusal.OtherWorkNotMoved);

        return task;
    }

    /// <summary>What assigning the task to <paramref name="seat" /> does, as the assignment itself decides it.</summary>
    private async Task<WorkloadReassignChoice> ChoiceOfAsync(TaskItem task, WorkloadSeat seat, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = default;
        Refusal? refusal = await RefusalOfAsync(async () => placement = await hands.PlaceAsync(task, AssignmentOf(task.Id, seat), cancellationToken));
        return new WorkloadReassignChoice(seat, refusal is null && placement.AssigneeId is null, refusal);
    }

    private static AssignTaskForm AssignmentOf(long taskId, WorkloadSeat seat) => new() { TaskId = taskId, PersonId = seat.PersonId, TeamId = seat.TeamId };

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
}
