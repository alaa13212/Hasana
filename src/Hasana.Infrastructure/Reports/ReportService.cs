using Hasana.Application.Reports;
using Hasana.Domain.Reports;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportService(IReportReader reader, IReportAskReader asks, IReportGrouper grouper, IOpenedReports openedReports) : IReportService
{
    public async Task<WorkReport> GetMineAsync(ReportQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await reader.ReadWindowAsync(query, cancellationToken);
        return await ReadAsync(reader.OpenMine(), new ShownReport(window, query.By), cancellationToken);
    }

    public Task<WorkReport> GetTeamAsync(long teamId, ReportQuery query, CancellationToken cancellationToken) =>
        GetAsync(new ReportSubject(ReportSubjectKind.Team, teamId), query, cancellationToken);

    public Task<WorkReport> GetProjectAsync(long projectId, ReportQuery query, CancellationToken cancellationToken) =>
        GetAsync(new ReportSubject(ReportSubjectKind.Project, projectId), query, cancellationToken);

    public Task<WorkReport> GetPortfolioAsync(long portfolioId, ReportQuery query, CancellationToken cancellationToken) =>
        GetAsync(new ReportSubject(ReportSubjectKind.Portfolio, portfolioId), query, cancellationToken);

    public Task<ReportGlance> GetMyGlanceAsync(CancellationToken cancellationToken) => GlanceAsync(reader.OpenMine(), cancellationToken);

    public async Task<ReportGlance> GetGlanceAsync(ReportSubject subject, CancellationToken cancellationToken) =>
        await GlanceAsync(await reader.OpenAsync(subject, cancellationToken), cancellationToken);

    private async Task<ReportGlance> GlanceAsync(ReportedWork work, CancellationToken cancellationToken)
    {
        ReportWindow window = await reader.ReadWindowAsync(new ReportQuery { Period = ReportPeriod.FourWeeks }, cancellationToken);
        ReportWindow before = window.Before;
        ReportReading reading = await reader.ReadAsync(work, new ReportSpan(before.Start, window.End, window.Calendar), cancellationToken);
        CountedWork now = reading.In(window);
        CountedWork then = reading.In(before);
        return new ReportGlance(window.Dates, CycleFigures.From(now.Tasks), CycleFigures.From(then.Tasks), ReviewFigures.From(now.Reviews, window.Moment), ReviewFigures.From(then.Reviews, window.MomentBefore))
        {
            CompletedByWeek = window.Weeks().Select(week => CycleFigures.From(now.Tasks.Where(task => week.Holds(task.CompletedAt)).ToList()).Completed).ToList(),
        };
    }

    private async Task<WorkReport> GetAsync(ReportSubject subject, ReportQuery query, CancellationToken cancellationToken)
    {
        ReportWindow window = await reader.ReadWindowAsync(query, cancellationToken);
        WorkReport report = await ReadAsync(await reader.OpenAsync(subject, cancellationToken), new ShownReport(window, query.By), cancellationToken);
        await openedReports.RememberAsync(subject, cancellationToken);
        return report;
    }

    private async Task<WorkReport> ReadAsync(ReportedWork work, ShownReport shown, CancellationToken cancellationToken)
    {
        ReportWindow window = shown.Window;
        ReportWindow before = window.Before;
        ReportReading reading = await reader.ReadAsync(work, new ReportSpan(before.Start, window.End, window.Calendar) { IsByTeam = work.Groupings.Contains(ReportGrouping.Team) }, cancellationToken);
        CountedWork now = reading.In(window);
        CountedWork then = reading.In(before);
        ReviewFigures reviews = ReviewFigures.From(now.Reviews, window.Moment);
        HashSet<long> counted = now.Reviews.Select(ask => ask.Times.Id).ToHashSet();
        return new WorkReport(window.Dates, CycleFigures.From(now.Tasks), CycleFigures.From(then.Tasks), reviews, ReviewFigures.From(then.Reviews, window.MomentBefore))
        {
            LeftOut = reading.Tasks.LeftOut.Count(window.Holds),
            Points = window.Parts().Select(part => new ReportPoint(part.Dates, CycleFigures.From(now.Tasks.Where(task => part.Holds(task.CompletedAt)).ToList()),
                ReviewFigures.From(now.Reviews.Where(ask => part.Holds(ask.Times.AskedAt)).ToList(), window.Moment))).ToList(),
            Breakdown = await BreakDownAsync(new GroupedWork(work, now), shown, cancellationToken),
            Awaited = reading.IsOfOnePerson ? null : new ReviewerTable(ReviewerRow.ListOf(reading.Asks.Where(ask => counted.Contains(ask.FirstAskId)), window.Moment), reviews),
            Given = work.TeamIds is { } teamIds ? ReviewerTable.From(await asks.ReadGivenAsync(teamIds, window, cancellationToken), window.Moment) : null,
        };
    }

    /// <summary>The figures of <paramref name="work" /> by the grouping picked, or the one it starts with when that does not fit.</summary>
    private async Task<ReportBreakdown> BreakDownAsync(GroupedWork work, ShownReport shown, CancellationToken cancellationToken)
    {
        GroupingChoice choice = GroupingChoice.From(await grouper.OfferAsync(work, cancellationToken), shown.By);
        return ReportBreakdown.From(choice, ReportRow.ListOf(await grouper.GroupAsync(work, choice.By, cancellationToken), shown.Window.Moment));
    }

    /// <summary>The days a Report is opened on and the grouping its reader picked, null for none.</summary>
    private readonly record struct ShownReport(ReportWindow Window, ReportGroupBy? By);
}
