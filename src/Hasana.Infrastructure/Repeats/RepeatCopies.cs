using Hasana.Application.Calendar;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Repeats;

internal sealed class RepeatCopies(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, IWorkingCalendarService calendars, TimeProvider clock) : IRepeatCopies
{
    public async Task MakeNextAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.Repeat is not { } repeat || task.DueDate is not { } due)
            return;

        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        DateOnly next = repeat.NextDate(calendar.Today, calendar);
        TaskItem copy = await new TreeCopy(db, changes, activity, new CopyPlan(task, next.DayNumber - due.DayNumber, clock.GetUtcNow())).MakeAsync(cancellationToken);
        copy.Repeat = repeat.MovedTo(next);
        task.Repeat = null;
        await changes.SaveSoFarAsync(cancellationToken);
        activity.Record(task, new ActivityChange(ActivityKind.NextCopyCreated, To: copy.Name, TargetId: copy.Id));
    }
}
