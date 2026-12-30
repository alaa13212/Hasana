using Hasana.Application.Calendar;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Repeats;

internal sealed class RepeatCopies(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, INoticeProducer notices, IWorkingCalendarService calendars, TimeProvider clock) : IRepeatCopies
{
    public async Task<TaskItem?> MakeNextAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (!task.HasNextCopy)
            return null;

        Repeat repeat = task.Repeat;
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly next = repeat.NextDate(calendar.Today, calendar);
        TreeCopy tree = new(db, changes, activity, new CopyPlan(task, next.DayNumber - task.DueDate.Value.DayNumber, clock.GetUtcNow()));
        TaskItem copy = await tree.MakeAsync(cancellationToken);
        copy.Repeat = repeat.MovedTo(next);
        task.Repeat = null;
        await changes.SaveSoFarAsync(cancellationToken);
        activity.Record(task, new ActivityChange(ActivityKind.NextCopyCreated, To: copy.Name, TargetId: copy.Id));
        foreach (TaskItem landed in tree.Copies.Where(made => made.IsInIntake))
            await notices.ProduceLandedAsync(landed, landed.AssigneeTeamId!.Value, cancellationToken);

        return copy;
    }
}
