using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>
///     The reviews and decisions of a Report by reviewer. One that passed through several of them stands in the row of each and counts once in
///     <paramref name="Everyone" />.
/// </summary>
public sealed record ReviewerTable(IReadOnlyList<ReviewerRow> Rows, ReviewFigures Everyone)
{
    /// <summary>The table of <paramref name="asks" />, with those waiting counted at <paramref name="moment" />.</summary>
    public static ReviewerTable From(IReadOnlyCollection<ReviewerAsk> asks, ReportMoment moment) => new(
        ReviewerRow.ListOf(asks, moment),
        ReviewFigures.From(asks.GroupBy(ask => ask.FirstAskId, ask => ask.Times).Select(AskTimes.Joined).ToList(), moment));
}
