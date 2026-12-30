using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class DailyCheckDays(HasanaDbContext db, TimeProvider clock) : IDailyCheckDays
{
    public async Task PassOverAsync(CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
            return;

        (DateOnly today, TimeOnly time) = (calendar.Today, calendar.TimeOfDay);
        await db.DailyChecks.ExecuteUpdateAsync(set => set.SetProperty(check => check.PassedOverOn, check => check.Time <= time ? today : null), cancellationToken);
    }
}
