using Hasana.Application.Calendar;
using Hasana.Application.Reports;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportService(HasanaDbContext db, ICurrentSession session, IWorkingCalendarService calendars, TimeProvider clock) : IReportService
{
    public async Task<MyReport> GetMineAsync(ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReportDates dates = query.DatesOn(calendar.Today);
        DateTimeOffset start = calendar.StartOf(dates.From);
        DateTimeOffset startBefore = calendar.StartOf(dates.Before().From);
        DateTimeOffset end = calendar.StartOf(dates.To.AddDays(1));
        long callerId = session.RequirePersonId();
        List<AskTimes> asks = await db.RoundAsks
            .Where(ask => ask.PersonId == callerId && !ask.IsFromImport && ask.Task.DeletedAt == null && ask.AskedAt >= startBefore && ask.AskedAt < end)
            .Select(AskTimes.FROM_ASK)
            .ToListAsync(cancellationToken);
        ILookup<bool, AskTimes> byPeriod = asks.ToLookup(ask => ask.AskedAt >= start);
        return new MyReport(
            dates,
            ReviewFigures.From(byPeriod[true].ToList(), new ReportMoment(calendar.Now, calendar)),
            ReviewFigures.From(byPeriod[false].ToList(), new ReportMoment(calendar.Now.AddDays(-dates.Days), calendar)));
    }
}
