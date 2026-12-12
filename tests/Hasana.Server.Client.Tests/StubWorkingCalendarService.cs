using Hasana.Application.Calendar;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IWorkingCalendarService" /> with the default work week in Riyadh.</summary>
internal sealed class StubWorkingCalendarService : IWorkingCalendarService
{
    public Task<CalendarSettings> GetCalendarSettingsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"));
}
