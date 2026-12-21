using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Projects;

/// <summary>Tells once of each open Milestone whose date time took past, through the change that holds it.</summary>
internal sealed class LateMilestoneWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LateMilestoneWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        IWorkChanges changes = services.GetRequiredService<IWorkChanges>();
        IQueryable<long> lateIds = db.Tasks.AsNoTracking().Where(TaskItem.MilestoneLateNewsOn(calendar.Today)).Select(task => task.Id);
        await ForEachIdAsync(lateIds, taskId => changes.ChangeTasksAsync([taskId], async () =>
            await db.Tasks.Where(task => task.Id == taskId).LoadAsync(cancellationToken), cancellationToken), cancellationToken);
    }
}
