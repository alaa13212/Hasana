using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Intake;

/// <summary>Sends one Inbox reminder when an Intake item first crosses its team's triage target.</summary>
internal sealed class TriageReminderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<TriageReminderWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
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
        Dictionary<long, int> targets = await db.Teams.AsNoTracking()
            .ToDictionaryAsync(team => team.Id, team => team.TriageTargetWorkingDays, cancellationToken);
        List<TaskItem> candidates = await db.Tasks.AsNoTracking()
            .Where(task => task.AssigneeTeamId != null && task.AssigneeId == null && task.ClosedAt == null
                           && task.IntakeEnteredAt != null && task.TriageTargetRemindedAt == null)
            .ToListAsync(cancellationToken);
        long[] overdueIds = candidates
            .Where(task => targets.TryGetValue(task.AssigneeTeamId!.Value, out int target) && task.IsPastTriageTarget(calendar, target))
            .Select(task => task.Id)
            .ToArray();
        if (overdueIds.Length == 0)
            return;

        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = services.GetRequiredService<INoticeProducer>();
        foreach (long taskId in overdueIds)
        {
            await changes.ChangeTasksAsync([taskId], async () =>
            {
                TaskItem? task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
                if (task is null || !task.IsInIntake || task.TriageTargetRemindedAt is not null
                    || !targets.TryGetValue(task.AssigneeTeamId!.Value, out int target)
                    || !task.IsPastTriageTarget(calendar, target))
                    return;

                task.TriageTargetRemindedAt = _clock.GetUtcNow();
                await notices.ProduceTriageTargetPassedAsync(task, task.AssigneeTeamId.Value, cancellationToken);
            }, cancellationToken);
        }
    }
}
