using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Repeats;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewFollowUp(HasanaDbContext db, IActivityLog activity, INoticeProducer notices, IWorkingCalendarService calendars, IJobQueue jobs, IMyTaskPlaces places, IChangeActor actor, IRepeatCopies repeats, IDependencyLinks dependencies, IWizardAsks wizardAsks, IExpectedFollowUp expected, TimeProvider clock) : IReviewFollowUp
{
    public Task ApplyAsync(TaskItem task, ReviewTransition transition, CancellationToken cancellationToken) =>
        ApplyAsync(new TracedTransition(task, transition, Record: null), cancellationToken);

    public async Task<TaskItem?> ApplyAsync(TracedTransition traced, CancellationToken cancellationToken)
    {
        (TaskItem task, ReviewTransition transition, StatusChange? record) = traced;
        activity.Record(task, transition.Activity);
        await expected.FollowAsync(task, transition, cancellationToken);
        bool didAwait = task.IsWithReviewers;
        transition.Reviews.NoteAwaitedOn(task, clock.GetUtcNow());
        long[] leadIds = transition.Reviews.IsLeftToLeads(task.IsClosed) ? (await db.ReadNearestLeadsAsync([task.AssigningTeamId], cancellationToken))[task.AssigningTeamId] : [];
        if (transition.Reviews.TakeStalls(task, leadIds) is { Count: > 0 } stalls)
        {
            await notices.ProduceStalledAsync(task, stalls, cancellationToken);
            await PutOnTopForLeadsAsync(task, stalls.Select(stall => stall.MoverId).Intersect(leadIds).ToArray(), cancellationToken);
        }

        bool isWithLeads = task.IsWithLeads(leadIds);
        if ((task.IsWithReviewers && !didAwait) || isWithLeads)
            await places.ForgetBackAsync([task], cancellationToken);

        DateOnly? due = task.DueDate;
        DueDatePause? pause = await FindOpenAsync(task.Id, cancellationToken);
        bool isPaused = transition.IsAwaited && !task.IsClosed && !task.IsMilestone;
        if (pause is null && transition.WaitedSince is { } since && await FindEndedAsync(task.Id, since, cancellationToken) is { } ended && (isPaused || !ended.IsDueDateChangedSince(task)))
        {
            ended.Reopen(task, clock.GetUtcNow());
            pause = ended;
        }

        if (pause is null && isPaused)
            db.DueDatePauses.Add(DueDatePause.Start(task, await calendars.ReadCalendarAsync(clock, cancellationToken)));
        else if (pause is not null && !isPaused)
        {
            await ResumeAsync(new Resumption(task, pause, due, transition.IsCalledOff), cancellationToken);
            if (record is not null)
                record.EndedPauseId = pause.Id;
        }

        if (task.DueDate != due)
            activity.Record(task, new ActivityChange(task.DueDate < due ? ActivityKind.DueDatePutBack : ActivityKind.DueDateExtended, due.ToIsoDate(), task.DueDate.ToIsoDate()));

        if (transition.Return is { } back)
            await ReturnAsync(task, back, cancellationToken);

        bool hasLeftWaiting = (didAwait || transition.WaitedSince is not null) && !task.IsWithReviewers && !task.IsClosed;
        if (hasLeftWaiting && !transition.IsCalledOff && !isWithLeads)
            await places.BringBackAsync(task, cancellationToken);

        bool isReopened = transition.PreviousStatus.IsClosed() && !transition.Status.IsClosed();
        if (isReopened && (transition.Reviews.Work?.HasPullRequest ?? false))
            await jobs.EnqueueAsync(new PullRequestRefresh(task.Id), cancellationToken);

        if (isReopened && db.Entry(task).Property(item => item.ClosedAt).OriginalValue is { } closedAt && await places.ReopenAsync(task, closedAt, cancellationToken) is { } reopened)
            record?.MovedPlaces.Add(reopened);

        if (isReopened)
        {
            await dependencies.HoldAgainAsync(task, record, cancellationToken);
            await wizardAsks.RenewOnTaskAsync(task.Id, cancellationToken);
        }

        if (new StatusStep(transition.PreviousStatus, task.Status, task.IsMilestone).IsCompletion && record is not { IsNoticeHeld: true })
            await notices.ProduceToRequesterAsync(task, NoticeKind.TaskCompleted, cancellationToken);

        if (transition.PreviousStatus.IsClosed() || !task.IsClosed)
            return null;

        TaskItem? nextCopy = await repeats.MakeNextAsync(task, cancellationToken);
        if (nextCopy is not null)
            transition.Reviews.Work?.Finalise(VerdictFinality.NextCopyMade);

        await dependencies.ReleaseAsync(task, record, cancellationToken);
        return nextCopy;
    }

    /// <summary>Puts <paramref name="task" /> on top of the My Tasks of each of the leads with <paramref name="leadIds" />, apart from its assignee.</summary>
    private async Task PutOnTopForLeadsAsync(TaskItem task, long[] leadIds, CancellationToken cancellationToken)
    {
        long[] comingToIds = leadIds.Where(leadId => leadId != task.AssigneeId).ToArray();
        if (comingToIds.Length == 0)
            return;

        await db.HoldPeopleSharedAsync(comingToIds, cancellationToken);
        foreach (long leadId in comingToIds)
            await places.PutAskedOnTopAsync(leadId, [task.Id], cancellationToken);
    }

    /// <summary>
    ///     Gives the task back to the person who handed it off, or to their team's Intake when they are deactivated or no longer in it,
    ///     and closes their link of the Request chain and every later one.
    /// </summary>
    private async Task ReturnAsync(TaskItem task, ChainReturn back, CancellationToken cancellationToken)
    {
        db.HandOffs.RemoveRange(await db.HandOffs.Where(handOff => handOff.TaskId == task.Id && handOff.Id >= back.HandOffId).ToListAsync(cancellationToken));
        bool isThere = await db.HoldsAssignableSeatAsync(back.TeamId, back.PersonId, cancellationToken);
        if (!isThere)
        {
            string teamName = await db.Teams.Where(team => team.Id == back.TeamId).Select(team => team.Name).SingleAsync(cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.ReturnedOnApprovalToIntake, To: teamName, TargetId: back.TeamId) { AssigneeTeamId = back.TeamId });
            await notices.ProduceLandedAsync(task, back.TeamId, cancellationToken);
            await notices.ProduceGivenAsync(GivenTask.Of(task, new AssignmentPlacement(back.TeamId)), cancellationToken);
            activity.RecordStartMoved(task, task.SendToIntake(back.TeamId, clock.GetUtcNow()));
            return;
        }

        activity.Record(task, new ActivityChange(ActivityKind.ReturnedOnApproval, TargetId: back.PersonId) { AssigneeTeamId = back.TeamId });
        if (back.PersonId != actor.PersonId && await db.TaskFollowers.FindAsync([task.Id, back.PersonId], cancellationToken) is null)
            db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = back.PersonId });

        AssignmentPlacement placement = new(back.TeamId, back.PersonId);
        await notices.ProduceAssignedAsync(task, back.PersonId, cancellationToken);
        await notices.ProduceGivenAsync(GivenTask.Of(task, placement), cancellationToken);
        task.Place(new AssignedPlacement(placement, null, clock.GetUtcNow()));
        task.LeaveIntake();
    }

    private Task<DueDatePause?> FindOpenAsync(long taskId, CancellationToken cancellationToken) =>
        db.OpenDueDatePauses.SingleOrDefaultAsync(pause => pause.TaskId == taskId, cancellationToken);

    /// <summary>The last pause of the task when a verdict given at <paramref name="answeredAt" /> came in it and it has ended since; null otherwise.</summary>
    private async Task<DueDatePause?> FindEndedAsync(long taskId, DateTimeOffset answeredAt, CancellationToken cancellationToken)
    {
        DueDatePause? last = await db.DueDatePauses.Where(pause => pause.TaskId == taskId).OrderByDescending(pause => pause.PausedAt).ThenByDescending(pause => pause.Id).FirstOrDefaultAsync(cancellationToken);
        return last is null || last.PausedAt > answeredAt || last.ResumedAt < answeredAt ? null : last;
    }

    /// <summary>
    ///     Ends the pause; a task that stays open has its dates moved out, by at least a working day unless what was asked was called off or waiting moved the
    ///     Due date earlier today.
    /// </summary>
    private async Task ResumeAsync(Resumption resumption, CancellationToken cancellationToken)
    {
        (TaskItem task, DueDatePause pause, DateOnly? due, bool isCalledOff) = resumption;
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        bool isPutBack = task.DueDate != due;
        bool hasLeastDay = !isCalledOff && !task.IsClosed && (isPutBack || !await db.TaskActivities.HasWaitingMovedDueDateAsync(task.Id, calendar.StartOf(calendar.Today), cancellationToken));
        int days = pause.Resume(calendar, hasLeastDay ? DueDatePause.LEAST_DAYS_WHEN_ANSWERED : 0);
        (DateOnly?, DateOnly?) before = (task.DueDate, task.OriginalDueDate);
        DueDateChange change = task.IsClosed || days == 0 ? default : task.ExtendDueDate(days, calendar);
        pause.NoteEnd(task, before);
        if (change.DidPassRequested && !(due > task.RequestedDate))
            await notices.ProduceDueDateExtendedAsync(task, change.Due, cancellationToken);
    }

    /// <summary>A pause of a task to end, the Due date the task had before the change that ends it, and whether what was asked was called off.</summary>
    private readonly record struct Resumption(TaskItem Task, DueDatePause Pause, DateOnly? DueDate, bool IsCalledOff);
}
