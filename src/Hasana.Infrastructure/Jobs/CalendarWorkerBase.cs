using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>A periodic worker that checks against the organisation's working calendar, and skips the check before setup or while the work week has no day.</summary>
internal abstract class CalendarWorkerBase(IServiceScopeFactory scopes, TimeProvider clock, ILogger logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    protected sealed override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        if (await db.FindCalendarAsync(Clock, cancellationToken) is not { } calendar)
            return;

        await CheckAsync(services, calendar, cancellationToken);
    }

    protected abstract Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken);
}
