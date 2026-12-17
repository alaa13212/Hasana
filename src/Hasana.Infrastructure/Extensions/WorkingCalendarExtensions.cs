using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class WorkingCalendarExtensions
{
    /// <summary>The organisation's working calendar as it is now.</summary>
    public static async Task<WorkingCalendar> ReadCalendarAsync(this IWorkingCalendarService calendars, TimeProvider clock, CancellationToken cancellationToken) =>
        new(await calendars.GetCalendarSettingsAsync(cancellationToken), clock);

    /// <summary>The working calendar for a background job; null before setup or while the work week has no day.</summary>
    public static async Task<WorkingCalendar?> FindCalendarAsync(this HasanaDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        CalendarSettings? settings = await db.CalendarSettings().SingleOrDefaultAsync(cancellationToken);
        return settings is null || settings.WorkWeek.Count == 0 ? null : new WorkingCalendar(settings, clock);
    }

    /// <summary>The organisation's work week and time zone.</summary>
    public static IQueryable<CalendarSettings> CalendarSettings(this HasanaDbContext db) =>
        db.Organisations.AsNoTracking().Select(organisation => new CalendarSettings(organisation.WorkWeek, organisation.TimeZone));
}
