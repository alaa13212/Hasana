using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reminds whoever is waited on the working day before a review or decision date and once after it, and the Author once after it.</summary>
internal sealed class ReviewReminderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReviewReminderWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        List<long> taskIds = await db.TasksToRemindOf(calendar).ToListAsync(cancellationToken);
        ITaskReviews reviews = services.GetRequiredService<ITaskReviews>();
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        foreach (long taskId in taskIds)
        {
            await changes.ChangeTasksAsync([taskId], async () =>
            {
                TaskItem? task = await db.Tasks.Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
                if (task is null || task.IsClosed)
                    return;

                TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
                IEnumerable<Reminder> due = (state.Work?.Deliverables ?? []).SelectMany(deliverable => deliverable.TakeReminders(calendar))
                    .Concat(state.DecisionRequests.SelectMany(decision => decision.TakeReminders(calendar)));
                await notices.ProduceRemindersAsync(task, due.ToList(), cancellationToken);
            }, cancellationToken);
        }
    }
}
