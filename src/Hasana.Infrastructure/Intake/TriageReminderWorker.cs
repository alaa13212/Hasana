using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Intake;

/// <summary>Sends one Inbox reminder when an Intake item first crosses its team's triage target.</summary>
internal sealed class TriageReminderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<TriageReminderWorker> logger) : BackgroundService
{
    private static readonly TimeSpan CHECK_INTERVAL = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Triage reminder worker failed while checking Intake items.");
            }

            await Task.Delay(CHECK_INTERVAL, clock, stoppingToken);
        }
    }

    private async Task CheckAsync(CancellationToken stoppingToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        CalendarSettings? settings = await db.Organisations.AsNoTracking()
            .Select(organisation => new CalendarSettings(organisation.WorkWeek, organisation.TimeZone))
            .SingleOrDefaultAsync(stoppingToken);
        if (settings is null || settings.WorkWeek.Count == 0)
            return;

        WorkingCalendar calendar = new(settings, clock);
        Dictionary<long, int> targets = await db.Teams.AsNoTracking()
            .ToDictionaryAsync(team => team.Id, team => team.TriageTargetWorkingDays, stoppingToken);
        List<TaskItem> candidates = await db.Tasks.AsNoTracking()
            .Where(task => task.AssigneeTeamId != null && task.AssigneeId == null && task.ClosedAt == null
                           && task.IntakeEnteredAt != null && task.TriageTargetRemindedAt == null)
            .ToListAsync(stoppingToken);
        long[] overdueIds = candidates
            .Where(task => targets.TryGetValue(task.AssigneeTeamId!.Value, out int target) && task.IsPastTriageTarget(calendar, target))
            .Select(task => task.Id)
            .ToArray();
        if (overdueIds.Length == 0)
            return;

        IWorkChanges changes = scope.ServiceProvider.GetRequiredService<IWorkChanges>();
        INoticeProducer notices = scope.ServiceProvider.GetRequiredService<INoticeProducer>();
        foreach (long taskId in overdueIds)
        {
            await changes.ChangeTasksAsync([taskId], async () =>
            {
                TaskItem? task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, stoppingToken);
                if (task is null || !task.IsInIntake || task.TriageTargetRemindedAt is not null
                    || !targets.TryGetValue(task.AssigneeTeamId!.Value, out int target)
                    || !task.IsPastTriageTarget(calendar, target))
                    return;

                task.TriageTargetRemindedAt = clock.GetUtcNow();
                await notices.ProduceTriageTargetPassedAsync(task, task.AssigneeTeamId.Value, stoppingToken);
            }, stoppingToken);
        }
    }
}
