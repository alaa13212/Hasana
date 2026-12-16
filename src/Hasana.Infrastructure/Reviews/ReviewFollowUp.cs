using Hasana.Application.Calendar;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewFollowUp(HasanaDbContext db, IActivityLog activity, INoticeProducer notices, IWorkingCalendarService calendars, TimeProvider clock) : IReviewFollowUp
{
    public async Task ApplyAsync(TaskItem task, ReviewTransition transition, CancellationToken cancellationToken)
    {
        activity.Record(task, transition.Activity);
        if (transition.Status == WorkStatus.ReviewRejected && transition.PreviousStatus != WorkStatus.ReviewRejected && task.RequesterId != task.AssigneeId)
            await notices.ProduceToRequesterAsync(task, NoticeKind.WorkRejected, cancellationToken);

        DueDatePause? pause = await FindOpenAsync(task.Id, cancellationToken);
        bool isPaused = transition.IsAwaited && !task.IsClosed;
        if (pause is null)
        {
            if (isPaused)
                db.DueDatePauses.Add(new DueDatePause { TaskId = task.Id, PausedAt = clock.GetUtcNow() });

            return;
        }

        if (!isPaused)
            await ResumeAsync(new Resumption(task, pause, transition.IsCalledOff), cancellationToken);
    }

    public async Task NoteDueDateChangedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (await FindOpenAsync(task.Id, cancellationToken) is { } pause)
            pause.DueDateChangedAt = clock.GetUtcNow();
    }

    private Task<DueDatePause?> FindOpenAsync(long taskId, CancellationToken cancellationToken) =>
        db.DueDatePauses.SingleOrDefaultAsync(pause => pause.TaskId == taskId && pause.ResumedAt == null, cancellationToken);

    /// <summary>Ends the pause; a task that stays open has its dates moved out, by at least a working day unless what was asked was called off.</summary>
    private async Task ResumeAsync(Resumption resumption, CancellationToken cancellationToken)
    {
        (TaskItem task, DueDatePause pause, bool isCalledOff) = resumption;
        WorkingCalendar calendar = new(await calendars.GetCalendarSettingsAsync(cancellationToken), clock);
        int days = pause.Resume(calendar, isCalledOff ? 0 : 1);
        if (task.IsClosed || days == 0)
            return;

        DueDateChange change = task.ExtendDueDate(days, calendar);
        if (change.From != change.To)
            activity.Record(task, new ActivityChange(ActivityKind.DueDateExtended, change.From.ToIsoDate(), change.To.ToIsoDate()));

        if (change.DidPassRequested)
            await notices.ProduceDueDateChangeAsync(task, change, cancellationToken);
    }

    /// <summary>A pause of a task to end, and whether what was asked was called off.</summary>
    private readonly record struct Resumption(TaskItem Task, DueDatePause Pause, bool IsCalledOff);
}
