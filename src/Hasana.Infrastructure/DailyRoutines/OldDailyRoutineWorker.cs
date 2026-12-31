using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>Removes what is kept of people's Daily routines and updates of days that are over, and the Skip dates that have passed.</summary>
internal sealed class OldDailyRoutineWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OldDailyRoutineWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        DateOnly today = calendar.Today;
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        await db.DailyRoutineDays.Where(day => day.Day < today).ExecuteDeleteAsync(cancellationToken);
        await db.TodaysUpdates.Where(update => update.Day < today).ExecuteDeleteAsync(cancellationToken);
        if (!await db.Organisations.AnyAsync(organisation => organisation.DailyRoutineSkipDates.Any(date => date < today), cancellationToken))
            return;

        await db.ChangeHoldingOrganisationAsync(async () =>
        {
            (await db.Organisations.SingleAsync(cancellationToken)).DropPassedSkipDates(today);
            await db.SaveChangesAsync(cancellationToken);
        });
    }
}
