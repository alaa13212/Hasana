using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Tells each assignee on the day an open task of theirs is due, and once when it turns late unless they got it later, while its Due date is not paused.</summary>
internal sealed class DueTaskWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DueTaskWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        IQueryable<TaskItem> untold = db.Tasks.Where(TaskItem.DueNewsOn(calendar.Today)).Where(task => !db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id));
        await ForEachIdAsync(untold.Select(task => task.Id), taskId => changes.ChangeTasksAsync([taskId], async () =>
        {
            if (await untold.SingleOrDefaultAsync(task => task.Id == taskId, cancellationToken) is { } task && task.TakeDueNews(calendar) is { } kind)
                await notices.ProduceDueAsync(task, kind, cancellationToken);
        }, cancellationToken), cancellationToken);
    }
}
