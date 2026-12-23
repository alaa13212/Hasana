using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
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
    private const int FOUR_WEEKS_DAYS = 28;

    public async Task<MyReport> GetMineAsync(ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReportDates dates = DatesOf(query, calendar.Today);
        DateTimeOffset start = calendar.StartOf(dates.From);
        DateTimeOffset startBefore = calendar.StartOf(dates.Before().From);
        DateTimeOffset end = calendar.StartOf(dates.To.AddDays(1));
        long callerId = session.PersonId!.Value;
        List<RoundAsk> asks = await db.RoundAsks.AsNoTracking()
            .Where(ask => ask.PersonId == callerId && !ask.IsFromImport && ask.Task.DeletedAt == null && ask.AskedAt >= startBefore && ask.AskedAt < end)
            .ToListAsync(cancellationToken);
        ILookup<bool, RoundAsk> byPeriod = asks.ToLookup(ask => ask.AskedAt >= start);
        return new MyReport(
            dates,
            ReviewFigures.From(byPeriod[true].ToList(), new ReportMoment(calendar.Now, calendar)),
            ReviewFigures.From(byPeriod[false].ToList(), new ReportMoment(calendar.Now.AddDays(-dates.Days), calendar)));
    }

    /// <summary>The days <paramref name="query" /> asks for as of <paramref name="today" />.</summary>
    private static ReportDates DatesOf(ReportPeriodQuery query, DateOnly today) => query.Period switch
    {
        ReportPeriod.FourWeeks => new ReportDates(today.AddDays(1 - FOUR_WEEKS_DAYS), today),
        ReportPeriod.ThreeMonths => LastMonths(3, today),
        ReportPeriod.SixMonths => LastMonths(6, today),
        ReportPeriod.TwelveMonths => LastMonths(12, today),
        _ => OwnDates(query),
    };

    private static ReportDates LastMonths(int months, DateOnly today) => new(today.AddMonths(-months).AddDays(1), today);

    /// <summary>The dates the reader picked, refused when one is missing, they are out of order or too many, or the calendar has no period before them.</summary>
    private static ReportDates OwnDates(ReportPeriodQuery query)
    {
        if (query is not { From: { } from, To: { } to } || from > to || to == DateOnly.MaxValue)
            throw new RefusedException(Refusal.InvalidReportPeriod);

        ReportDates dates = new(from, to);
        if (dates.Days > ReportPeriodQuery.MAX_DAYS || from.DayNumber <= dates.Days)
            throw new RefusedException(Refusal.InvalidReportPeriod);

        return dates;
    }
}
