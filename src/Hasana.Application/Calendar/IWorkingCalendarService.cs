using Hasana.Domain.Calendar;
using Hasana.RemoteService;

namespace Hasana.Application.Calendar;

[RemoteService]
public interface IWorkingCalendarService
{
    /// <summary>The organisation's work week and time zone as they are now.</summary>
    Task<CalendarSettings> GetCalendarSettingsAsync(CancellationToken cancellationToken);
}
