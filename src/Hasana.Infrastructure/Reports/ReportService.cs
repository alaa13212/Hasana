using Hasana.Application.Calendar;
using Hasana.Application.Reports;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportService(HasanaDbContext db, ICurrentSession session, IProjectAccess projects, ICycleTimeReader cycleTimes, IWorkingCalendarService calendars, TimeProvider clock)
    : IReportService
{
    /// <summary>How many asks are read at once.</summary>
    private const int ASKS_PER_PAGE = 1000;

    public async Task<MyReport> GetMineAsync(ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await ReadWindowAsync(query, cancellationToken);
        long callerId = session.RequirePersonId();
        ILookup<bool, AskTimes> asks = await ReadAsksAsync(new CountedAsks(db.RoundAsks.Where(ask => ask.PersonId == callerId), AskTimes.FROM_ASK), window, cancellationToken);
        return new MyReport(window.Dates, ReviewFigures.From(asks[true].ToList(), window.Moment), ReviewFigures.From(asks[false].ToList(), window.MomentBefore));
    }

    public async Task<ProjectReport> GetProjectAsync(long projectId, ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await ReadWindowAsync(query, cancellationToken);
        await projects.RequireReadAsync(projectId, cancellationToken);
        IQueryable<long> taskIds = db.TaskIdsReadThrough(projectId);
        ILookup<bool, AskTimes> asks = await ReadAsksAsync(CountedAsks.OfReviews(db, taskIds), window, cancellationToken);
        CycleTimeReading completed = await cycleTimes.ReadAsync(new CompletedWork(projectId, window.StartBefore, window.End), window.Calendar, cancellationToken);
        ILookup<bool, CycleTime> tasks = completed.Times.ToLookup(task => window.Holds(task.CompletedAt));
        return new ProjectReport(window.Dates, CycleFigures.From(tasks[true].ToList()), CycleFigures.From(tasks[false].ToList()),
            ReviewFigures.From(asks[true].ToList(), window.Moment), ReviewFigures.From(asks[false].ToList(), window.MomentBefore))
        {
            LeftOut = completed.LeftOut.Count(window.Holds),
            Points = window.Parts().Select(part => new ReportPoint(part.Dates, CycleFigures.From(tasks[true].Where(task => part.Holds(task.CompletedAt)).ToList()),
                ReviewFigures.From(asks[true].Where(ask => part.Holds(ask.AskedAt)).ToList(), window.Moment))).ToList(),
        };
    }

    private async Task<ReportWindow> ReadWindowAsync(ReportPeriodQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return new ReportWindow(query.DatesOn(calendar.Today), calendar);
    }

    /// <summary>The times of <paramref name="asks" /> made in Hasana on tasks not deleted: those of the period under true, those of the period before under false.</summary>
    private static async Task<ILookup<bool, AskTimes>> ReadAsksAsync(CountedAsks asks, ReportWindow window, CancellationToken cancellationToken)
    {
        DateTimeOffset startBefore = window.StartBefore;
        DateTimeOffset end = window.End;
        IQueryable<RoundAsk> counted = asks.Asks.Where(ask => !ask.IsFromImport && ask.Task.DeletedAt == null && ask.AskedAt >= startBefore && ask.AskedAt < end);
        List<AskTimes> times = new();
        for (long after = 0; ;)
        {
            long last = after;
            List<AskTimes> page = await counted.Where(ask => ask.Id > last).OrderBy(ask => ask.Id).Select(asks.TimesOf).Take(ASKS_PER_PAGE).ToListAsync(cancellationToken);
            times.AddRange(page);
            if (page.Count < ASKS_PER_PAGE)
                return times.ToLookup(ask => window.Holds(ask.AskedAt));

            after = page[^1].Id;
        }
    }
}
