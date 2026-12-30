using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>Removes what is kept of people's Daily routines of days that are over.</summary>
internal sealed class OldDailyRoutineWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OldDailyRoutineWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        DateOnly today = calendar.Today;
        await services.GetRequiredService<HasanaDbContext>().DailyRoutineDays.Where(day => day.Day < today).ExecuteDeleteAsync(cancellationToken);
    }
}
