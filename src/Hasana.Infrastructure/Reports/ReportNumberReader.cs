using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.SignIn;
using Hasana.Domain.Calendar;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportNumberReader(ICurrentSession session, IReportReader reader, IReportAskReader asks, IReportGrouper grouper) : IReportNumberReader
{
    public async Task<ReportNumberReading> ReadAsync(ReportCondition condition, CancellationToken cancellationToken)
    {
        ReportCondition.Enforce(condition);
        if (condition.PersonId is { } personId && personId != session.RequirePersonId())
            throw NotShown();

        ReportWindow window = await reader.ReadWindowAsync(new ReportQuery { Period = ReportPeriod.OwnDates, From = condition.Dates!.From, To = condition.Dates.To }, cancellationToken);
        ReportedWork work = condition.Subject is { } subject ? await reader.OpenAsync(subject, cancellationToken) : reader.OpenMine();
        if (condition.IsGiven)
            return OfReviews(ReviewsOf(await asks.ReadGivenAsync(work.TeamIds!, window, cancellationToken), condition.Reviewer), new NumberIn(condition.Number, window));

        ReportReading reading = await reader.ReadAsync(work, new ReportSpan(window.Start, window.End, window.Calendar) { IsByTeam = condition.By?.Grouping == ReportGrouping.Team }, cancellationToken);
        if (condition.Reviewer is not null)
            return OfReviews(ReviewsOf(reading.Asks, condition.Reviewer), new NumberIn(condition.Number, window));

        CountedWork counted = reading.In(window);
        ReportGroup group = condition is { By: { } by, Row: { } row }
            ? await RowAsync(new GroupedWork(work, counted), (by, row), cancellationToken)
            : new ReportGroup(ReportRowKey.NONE, null, counted.Tasks, counted.Reviews);
        return condition.Number.IsOfReviews
            ? OfReviews(group.Reviews, new NumberIn(condition.Number, window))
            : new ReportNumberReading(CycleFigures.CountedIn(condition.Number, group.Tasks).ToDictionary(counting => counting.Task.TaskId, counting => new ReportedTask(counting.Time, [])), 0);
    }

    private static RefusedException NotShown() => new(Refusal.ReportNumberNotShown);

    /// <summary>The reviews among <paramref name="asks" />, each once, or those in the row of <paramref name="reviewer" />, by the last time they were asked for it.</summary>
    private static List<CountedAsk> ReviewsOf(IEnumerable<ReviewerAsk> asks, Reviewer? reviewer)
    {
        if (reviewer is not { } wanted)
            return asks.GroupBy(ask => ask.FirstAskId).Select(CountedAsk.Joined).ToList();

        List<CountedAsk> reviews = asks.Where(ask => ask.Reviewer.Kind == wanted.Kind && ask.Reviewer.Id == wanted.Id).GroupBy(ask => ask.FirstAskId).Select(CountedAsk.LastOf).ToList();
        return wanted.Kind == ReviewerKind.Others || reviews.Count == 0 ? throw NotShown() : reviews;
    }

    private static ReportNumberReading OfReviews(IEnumerable<CountedAsk> reviews, NumberIn wanted)
    {
        (ReportNumber number, ReportWindow window) = wanted;
        WorkingCalendar calendar = window.Calendar;
        List<CountedAsk> counted = reviews.Where(ask => ask.IsIn(number, window.Moment)).ToList();
        Dictionary<long, ReportedTask> tasks = counted.Where(ask => ask.Asked is not null)
            .GroupBy(ask => ask.TaskId, ask => ReportedReview.From(ask, calendar)!)
            .ToDictionary(task => task.Key, task => new ReportedTask(task.Max(review => review.Time), task.OrderByDescending(review => review.Time).ToList()));
        return new ReportNumberReading(tasks, counted.Count(ask => ask.Asked is null));
    }

    private async Task<ReportGroup> RowAsync(GroupedWork work, (ReportGroupBy By, ReportRowKey Row) wanted, CancellationToken cancellationToken)
    {
        if (!(await grouper.OfferAsync(work, cancellationToken)).Any(offered => offered.Folded == wanted.By.Folded))
            throw NotShown();

        List<ReportGroup> rows = (await grouper.GroupAsync(work, wanted.By, cancellationToken)).Where(group => group.Key.Folded == wanted.Row.Folded).ToList();
        return rows.Count == 0 ? throw NotShown() : rows[0];
    }

    /// <summary>A number of reviews and the days it counts.</summary>
    private readonly record struct NumberIn(ReportNumber Number, ReportWindow Window);
}
