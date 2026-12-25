using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>What became of the reviews and decisions one reviewer was asked for, each counted once by the last time they were asked for it.</summary>
public sealed record ReviewerRow(Reviewer Reviewer, ReviewFigures Figures)
{
    /// <summary>A row for each reviewer among <paramref name="asks" />, with those waiting counted at <paramref name="moment" />.</summary>
    public static IReadOnlyList<ReviewerRow> ListOf(IEnumerable<ReviewerAsk> asks, ReportMoment moment) => asks
        .GroupBy(ask => ask.Reviewer)
        .Select(reviewer => new ReviewerRow(reviewer.Key, ReviewFigures.From(reviewer.GroupBy(ask => ask.FirstAskId, ask => ask.Times).Select(AskTimes.LastOf).ToList(), moment)))
        .OrderBy(row => row.Reviewer.Kind)
        .ToList();
}
