using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Calendar;

internal sealed class WorkingCalendarService(HasanaDbContext db) : IWorkingCalendarService
{
    public Task<CalendarSettings> GetCalendarSettingsAsync(CancellationToken cancellationToken) =>
        db.Organisations.AsNoTracking()
            .Select(organisation => new CalendarSettings(organisation.WorkWeek, organisation.TimeZone))
            .SingleAsync(cancellationToken);
}
