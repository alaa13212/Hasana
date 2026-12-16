using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reminds whoever is waited on the working day before a review or decision date and once after it, and the Author once after it.</summary>
internal sealed class ReviewReminderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReviewReminderWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    /// <summary>How many days ahead a date can be and still have the last working day before it reached.</summary>
    private const int HORIZON_DAYS = 7;

    private readonly TimeProvider _clock = clock;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        CalendarSettings? settings = await db.Organisations.AsNoTracking()
            .Select(organisation => new CalendarSettings(organisation.WorkWeek, organisation.TimeZone))
            .SingleOrDefaultAsync(cancellationToken);
        if (settings is null || settings.WorkWeek.Count == 0)
            return;

        WorkingCalendar calendar = new(settings, _clock);
        DateOnly today = calendar.Today;
        DateOnly horizon = today.AddDays(HORIZON_DAYS);
        List<long> taskIds = await db.Tasks.AsNoTracking()
            .Where(task => task.ClosedAt == null
                           && (task.Review!.Deliverables.Any(deliverable => deliverable.Rounds.Any(round => round.EndedAt == null && round.DueDate <= horizon))
                               || task.DecisionRequests.Any(decision => decision.Rounds.Any(round => round.EndedAt == null && round.Outcome == null && round.AnswerBy <= horizon))))
            .Select(task => task.Id)
            .ToListAsync(cancellationToken);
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
                foreach (Reminder reminder in due.ToList())
                    await notices.ProduceReminderAsync(task, reminder, cancellationToken);
            }, cancellationToken);
        }
    }
}
