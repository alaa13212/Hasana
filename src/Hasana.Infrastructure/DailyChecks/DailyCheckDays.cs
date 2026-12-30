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
        await db.DailyChecks.Where(check => check.Time <= time && (check.SettledOn == null || check.SettledOn < today))
            .ExecuteUpdateAsync(set => set.SetProperty(check => check.SettledOn, today), cancellationToken);
    }
}
